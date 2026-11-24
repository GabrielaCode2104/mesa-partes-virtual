using System.Diagnostics;
using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Cache;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace MesaPartes.Api.IntegrationTests.Cache;

/// <summary>
/// T056 con un contenedor de Redis real (R-10, principio VI): claves calificadas por institución, vigencias, invalidación
/// por clave y por etiqueta, nivel distribuido compartido entre réplicas, entradas solo en memoria y degradación cuando
/// Redis cae.
/// </summary>
public sealed class CacheTests : IAsyncLifetime
{
    private readonly RedisContainer _redis = new RedisBuilder("redis:7").Build();
    private readonly List<ServiceProvider> _proveedores = [];

    private static readonly Guid InstitucionA = Guid.CreateVersion7();
    private static readonly Guid InstitucionB = Guid.CreateVersion7();

    private const string EntornoDePrueba = "pruebas";

    public async ValueTask InitializeAsync() => await _redis.StartAsync();

    public async ValueTask DisposeAsync()
    {
        foreach (var proveedor in _proveedores)
        {
            await proveedor.DisposeAsync();
        }

        await _redis.DisposeAsync();
    }

    // ---------- claves ----------

    [Fact]
    public void La_clave_siempre_lleva_el_ambito_de_institucion_o_de_plataforma()
    {
        Assert.Equal($"inst:{InstitucionA:D}:ident:x", CacheDeInstitucion.ClaveCalificada(InstitucionA, "ident:x"));
        Assert.Equal("plat:sub:losandes", CacheDeInstitucion.ClaveCalificada(null, "sub:losandes"));
        Assert.Throws<ArgumentException>(() => CacheDeInstitucion.ClaveCalificada(InstitucionA, " "));
    }

    [Fact]
    public async Task La_misma_clave_en_dos_instituciones_son_entradas_distintas()
    {
        var cache = Crear();
        var clave = ClavesDeCache.Calendario(InstitucionA); // misma clave textual para las dos

        var deA = await cache.ObtenerOCrearAsync(InstitucionA, clave, _ => ValueTask.FromResult("de A"), TimeSpan.FromMinutes(1));
        var deB = await cache.ObtenerOCrearAsync(InstitucionB, clave, _ => ValueTask.FromResult("de B"), TimeSpan.FromMinutes(1));

        Assert.Equal("de A", deA);
        Assert.Equal("de B", deB);
    }

    [Fact]
    public async Task En_Redis_toda_clave_lleva_el_ambito_de_su_institucion_o_de_plataforma()
    {
        var cache = Crear();
        await cache.ObtenerOCrearAsync(InstitucionA, "k1", _ => ValueTask.FromResult("a"), TimeSpan.FromMinutes(1));
        await cache.ObtenerOCrearAsync(null, ClavesDeCache.Subdominio("losandes"), _ => ValueTask.FromResult("b"), TimeSpan.FromMinutes(1));

        var claves = await ClavesEnRedisAsync();

        Assert.NotEmpty(claves);
        Assert.All(
            claves.Where(c => !c.Contains("__tag", StringComparison.Ordinal) && !c.Contains("tag:", StringComparison.Ordinal)),
            clave => Assert.Matches($@"^{CacheConfiguracion.PrefijoDeInstancia(EntornoDePrueba)}(inst:[0-9a-f-]{{36}}:|plat:)", clave));
    }

    // ---------- entornos que comparten Redis (P040) ----------

    [Fact]
    public async Task Todas_las_claves_de_Redis_llevan_el_prefijo_del_entorno_incluidas_las_etiquetas()
    {
        var cache = Crear("desarrollo");
        var usuario = Guid.NewGuid();
        await cache.ObtenerOCrearAsync(
            InstitucionA, "k", _ => ValueTask.FromResult("a"), TimeSpan.FromMinutes(1), [ClavesDeCache.EtiquetaDeUsuario(usuario)]);
        await cache.InvalidarEtiquetaAsync(ClavesDeCache.EtiquetaDeUsuario(usuario));
        await EsperarClaveEnRedisAsync("inst:");

        var claves = await ClavesEnRedisAsync();

        Assert.NotEmpty(claves);
        Assert.All(claves, clave => Assert.StartsWith("mpv:desarrollo:", clave, StringComparison.Ordinal));
        Assert.Contains(claves, clave => clave.Contains("usuario:", StringComparison.Ordinal)); // la etiqueta también va con prefijo
    }

    [Fact]
    public async Task Dos_entornos_que_comparten_el_mismo_Redis_no_ven_las_entradas_del_otro()
    {
        var desarrollo = Crear("desarrollo");
        var pruebas = Crear("pruebas");
        var subdominio = ClavesDeCache.Subdominio("errores");

        await desarrollo.ObtenerOCrearAsync(null, subdominio, _ => ValueTask.FromResult("institución del entorno de desarrollo"), TimeSpan.FromMinutes(1));
        await EsperarClaveEnRedisAsync(subdominio);

        // El otro entorno, con la memoria vacía y el mismo Redis, no hereda la resolución: ejecuta su propia fábrica.
        var enPruebas = await pruebas.ObtenerOCrearAsync(null, subdominio, _ => ValueTask.FromResult("institución del entorno de pruebas"), TimeSpan.FromMinutes(1));

        Assert.Equal("institución del entorno de pruebas", enPruebas);
    }

    [Fact]
    public async Task Dos_replicas_del_mismo_entorno_si_comparten_las_entradas()
    {
        var primera = Crear("produccion");
        var segunda = Crear("Produccion"); // el nombre del entorno no distingue mayúsculas

        await primera.ObtenerOCrearAsync(null, "sub:x", _ => ValueTask.FromResult("de la primera"), TimeSpan.FromMinutes(1));
        await EsperarClaveEnRedisAsync("sub:x");

        Assert.Equal("de la primera", await segunda.ObtenerOCrearAsync(null, "sub:x", _ => ValueTask.FromResult("no debe crearse"), TimeSpan.FromMinutes(1)));
    }

    // ---------- vigencia y reutilización ----------

    [Fact]
    public async Task El_valor_se_crea_una_sola_vez_mientras_vive()
    {
        var cache = Crear();
        var llamadas = 0;
        ValueTask<string> Fabrica(CancellationToken _)
        {
            llamadas++;
            return ValueTask.FromResult("valor");
        }

        await cache.ObtenerOCrearAsync(InstitucionA, "k", Fabrica, TimeSpan.FromMinutes(1));
        await cache.ObtenerOCrearAsync(InstitucionA, "k", Fabrica, TimeSpan.FromMinutes(1));

        Assert.Equal(1, llamadas);
    }

    [Fact]
    public async Task El_valor_expira_segun_su_vigencia()
    {
        var cache = Crear();
        var llamadas = 0;
        ValueTask<int> Fabrica(CancellationToken _) => ValueTask.FromResult(++llamadas);

        await cache.ObtenerOCrearAsync(InstitucionA, "corta", Fabrica, TimeSpan.FromSeconds(1));
        await Task.Delay(TimeSpan.FromMilliseconds(1600), TestContext.Current.CancellationToken);
        var segundo = await cache.ObtenerOCrearAsync(InstitucionA, "corta", Fabrica, TimeSpan.FromSeconds(1));

        Assert.Equal(2, segundo);
    }

    [Fact]
    public async Task Dos_replicas_comparten_el_nivel_distribuido()
    {
        var primera = Crear();
        var segunda = Crear();

        await primera.ObtenerOCrearAsync(InstitucionA, "compartida", _ => ValueTask.FromResult("creada por la primera"), TimeSpan.FromMinutes(1));
        await EsperarClaveEnRedisAsync("compartida"); // HybridCache escribe en el nivel distribuido sin bloquear la respuesta
        var leido = await segunda.ObtenerOCrearAsync(
            InstitucionA, "compartida", _ => ValueTask.FromResult("no debe crearse"), TimeSpan.FromMinutes(1));

        Assert.Equal("creada por la primera", leido);
    }

    // ---------- invalidación ----------

    [Fact]
    public async Task Invalidar_una_clave_obliga_a_crear_el_valor_de_nuevo()
    {
        var cache = Crear();
        var llamadas = 0;
        ValueTask<int> Fabrica(CancellationToken _) => ValueTask.FromResult(++llamadas);

        await cache.ObtenerOCrearAsync(InstitucionA, "k", Fabrica, TimeSpan.FromMinutes(1));
        await cache.InvalidarAsync(InstitucionA, "k");
        var nuevo = await cache.ObtenerOCrearAsync(InstitucionA, "k", Fabrica, TimeSpan.FromMinutes(1));

        Assert.Equal(2, nuevo);
    }

    [Fact]
    public async Task Invalidar_la_etiqueta_de_una_institucion_solo_afecta_a_esa_institucion()
    {
        var cache = Crear();
        var versionA = 0;
        var versionB = 0;
        await cache.ObtenerOCrearAsync(InstitucionA, "cal", _ => ValueTask.FromResult(++versionA), TimeSpan.FromMinutes(1));
        await cache.ObtenerOCrearAsync(InstitucionB, "cal", _ => ValueTask.FromResult(++versionB), TimeSpan.FromMinutes(1));

        await cache.InvalidarEtiquetaAsync(ClavesDeCache.EtiquetaDeInstitucion(InstitucionA));

        var deA = await cache.ObtenerOCrearAsync(InstitucionA, "cal", _ => ValueTask.FromResult(++versionA), TimeSpan.FromMinutes(1));
        var deB = await cache.ObtenerOCrearAsync(InstitucionB, "cal", _ => ValueTask.FromResult(++versionB), TimeSpan.FromMinutes(1));
        Assert.Equal(2, deA); // se volvió a crear
        Assert.Equal(1, deB); // intacta
    }

    [Fact]
    public async Task Invalidar_la_etiqueta_de_un_usuario_revoca_todas_sus_sesiones_cacheadas()
    {
        var cache = Crear();
        var usuario = Guid.CreateVersion7();
        var otro = Guid.CreateVersion7();
        var sesionesCreadas = 0;
        var sesion1 = Guid.CreateVersion7();
        var sesion2 = Guid.CreateVersion7();
        var sesionDeOtro = Guid.CreateVersion7();
        ValueTask<int> Fabrica(CancellationToken _) => ValueTask.FromResult(++sesionesCreadas);

        await cache.ObtenerOCrearAsync(InstitucionA, ClavesDeCache.Sesion(sesion1), Fabrica, ClavesDeCache.VigenciaDeSesion, [ClavesDeCache.EtiquetaDeUsuario(usuario)]);
        await cache.ObtenerOCrearAsync(InstitucionA, ClavesDeCache.Sesion(sesion2), Fabrica, ClavesDeCache.VigenciaDeSesion, [ClavesDeCache.EtiquetaDeUsuario(usuario)]);
        await cache.ObtenerOCrearAsync(InstitucionA, ClavesDeCache.Sesion(sesionDeOtro), Fabrica, ClavesDeCache.VigenciaDeSesion, [ClavesDeCache.EtiquetaDeUsuario(otro)]);
        Assert.Equal(3, sesionesCreadas);

        await cache.InvalidarEtiquetaAsync(ClavesDeCache.EtiquetaDeUsuario(usuario));

        await cache.ObtenerOCrearAsync(InstitucionA, ClavesDeCache.Sesion(sesion1), Fabrica, ClavesDeCache.VigenciaDeSesion, [ClavesDeCache.EtiquetaDeUsuario(usuario)]);
        await cache.ObtenerOCrearAsync(InstitucionA, ClavesDeCache.Sesion(sesion2), Fabrica, ClavesDeCache.VigenciaDeSesion, [ClavesDeCache.EtiquetaDeUsuario(usuario)]);
        await cache.ObtenerOCrearAsync(InstitucionA, ClavesDeCache.Sesion(sesionDeOtro), Fabrica, ClavesDeCache.VigenciaDeSesion, [ClavesDeCache.EtiquetaDeUsuario(otro)]);
        Assert.Equal(5, sesionesCreadas); // solo se recrearon las dos del usuario
    }

    // ---------- solo en memoria ----------

    [Fact]
    public async Task Una_entrada_solo_en_memoria_no_llega_a_Redis_pero_si_se_reutiliza()
    {
        var cache = Crear();
        var llamadas = 0;
        ValueTask<string> Fabrica(CancellationToken _)
        {
            llamadas++;
            return ValueTask.FromResult("dek");
        }

        await cache.ObtenerOCrearAsync(InstitucionA, "solo-memoria", Fabrica, ClavesDeCache.VigenciaDeClaveDeDatos, soloEnMemoria: true);
        await cache.ObtenerOCrearAsync(InstitucionA, "solo-memoria", Fabrica, ClavesDeCache.VigenciaDeClaveDeDatos, soloEnMemoria: true);

        Assert.Equal(1, llamadas);
        Assert.DoesNotContain(await ClavesEnRedisAsync(), c => c.Contains("solo-memoria", StringComparison.Ordinal));
    }

    // ---------- degradación ----------

    [Fact]
    public async Task Si_Redis_cae_el_servicio_sigue_con_la_memoria_y_con_la_fabrica_sin_excepciones()
    {
        var cache = Crear();
        await cache.ObtenerOCrearAsync(InstitucionA, "antes", _ => ValueTask.FromResult("v1"), TimeSpan.FromMinutes(1));

        await _redis.StopAsync(TestContext.Current.CancellationToken);

        // Lo que ya estaba en memoria se sigue sirviendo; lo nuevo se crea con la fábrica (la base de datos).
        var enMemoria = await cache.ObtenerOCrearAsync(InstitucionA, "antes", _ => ValueTask.FromResult("no"), TimeSpan.FromMinutes(1));
        var cronometro = Stopwatch.StartNew();
        var nuevo = await cache.ObtenerOCrearAsync(InstitucionA, "despues", _ => ValueTask.FromResult("v2"), TimeSpan.FromMinutes(1));
        cronometro.Stop();
        await cache.InvalidarAsync(InstitucionA, "despues");
        await cache.InvalidarEtiquetaAsync(ClavesDeCache.EtiquetaDeInstitucion(InstitucionA));

        Assert.Equal("v1", enMemoria);
        Assert.Equal("v2", nuevo);
        Assert.True(cronometro.Elapsed < TimeSpan.FromSeconds(10), $"La degradación tardó {cronometro.Elapsed}.");
    }

    [Fact]
    public async Task Si_Redis_cae_invalidar_no_falla_y_retira_la_entrada_local()
    {
        var cache = Crear();
        var llamadas = 0;
        ValueTask<int> Fabrica(CancellationToken _) => ValueTask.FromResult(++llamadas);
        await cache.ObtenerOCrearAsync(InstitucionA, "sesion", Fabrica, TimeSpan.FromMinutes(1));

        await _redis.StopAsync(TestContext.Current.CancellationToken);
        await cache.InvalidarAsync(InstitucionA, "sesion");

        Assert.Equal(2, await cache.ObtenerOCrearAsync(InstitucionA, "sesion", Fabrica, TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public async Task Sin_cadena_de_Redis_el_cache_funciona_solo_en_memoria()
    {
        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.AgregarCacheDeInstitucion(null, EntornoDePrueba);
        var proveedor = servicios.BuildServiceProvider();
        _proveedores.Add(proveedor);
        var cache = new CacheDePrueba(proveedor.GetRequiredService<ICacheDeInstitucion>());

        var valor = await cache.ObtenerOCrearAsync(InstitucionA, "k", _ => ValueTask.FromResult(42), TimeSpan.FromMinutes(1));

        Assert.Equal(42, valor);
    }

    [Fact]
    public void La_conexion_a_Redis_no_aborta_el_arranque_y_tiene_tiempos_cortos()
    {
        var opciones = CacheConfiguracion.ConfigurarRedis("localhost:1");

        Assert.False(opciones.AbortOnConnectFail);
        Assert.Equal(500, opciones.ConnectTimeout);
        Assert.Equal(500, opciones.AsyncTimeout);
    }

    // ---------- Apoyo ----------

    /// <summary>Envuelve el caché pasando siempre el token de cancelación de la prueba (xUnit1051).</summary>
    private sealed class CacheDePrueba(ICacheDeInstitucion cache)
    {
        public ValueTask<T> ObtenerOCrearAsync<T>(
            Guid? institucionId, string clave, Func<CancellationToken, ValueTask<T>> fabrica, TimeSpan vigencia,
            IEnumerable<string>? etiquetas = null, bool soloEnMemoria = false)
            => cache.ObtenerOCrearAsync(
                institucionId, clave, fabrica, vigencia, etiquetas, soloEnMemoria, TestContext.Current.CancellationToken);

        public ValueTask InvalidarAsync(Guid? institucionId, string clave)
            => cache.InvalidarAsync(institucionId, clave, TestContext.Current.CancellationToken);

        public ValueTask InvalidarEtiquetaAsync(string etiqueta)
            => cache.InvalidarEtiquetaAsync(etiqueta, TestContext.Current.CancellationToken);
    }

    private CacheDePrueba Crear(string entorno = EntornoDePrueba) => new(CrearPuerto(entorno));

    private ICacheDeInstitucion CrearPuerto(string entorno = EntornoDePrueba)
    {
        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.AgregarCacheDeInstitucion(_redis.GetConnectionString(), entorno);
        var proveedor = servicios.BuildServiceProvider();
        _proveedores.Add(proveedor);
        return proveedor.GetRequiredService<ICacheDeInstitucion>();
    }

    private async Task EsperarClaveEnRedisAsync(string fragmento)
    {
        for (var intento = 0; intento < 40; intento++)
        {
            if ((await ClavesEnRedisAsync()).Any(c => c.Contains(fragmento, StringComparison.Ordinal)))
            {
                return;
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        Assert.Fail($"La clave '{fragmento}' no llegó a Redis en 2 s.");
    }

    private async Task<List<string>> ClavesEnRedisAsync()
    {
        await using var conexion = await ConnectionMultiplexer.ConnectAsync(_redis.GetConnectionString());
        var servidor = conexion.GetServer(conexion.GetEndPoints()[0]);
        return servidor.Keys(pattern: "*").Select(k => k.ToString()).ToList();
    }
}
