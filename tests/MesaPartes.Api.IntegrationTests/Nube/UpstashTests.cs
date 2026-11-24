using System.Diagnostics;
using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Cache;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace MesaPartes.Api.IntegrationTests.Nube;

/// <summary>
/// T058 (R-10, R-23): HybridCache con Redis de Upstash como nivel distribuido (L2), de la categoría <c>Cloud</c>. Se ejecuta a
/// mano (<c>--filter-trait "Categoria=Cloud"</c>) y se omite sola si no existe <c>ConnectionStrings:Redis</c> (el CI no la
/// tiene). Upstash no entrega estadísticas por <c>INFO</c>, así que los comandos se cuentan en el cliente con los contadores
/// del multiplexor, que incluyen los internos (conexión y mantenimiento). El plan Free permite 500 000 comandos al mes: las
/// cotas de <see cref="Costo_en_comandos_de_cada_operacion_de_la_cache"/> son el presupuesto de <c>research.md</c> R-23 y
/// fallan si una actualización de la biblioteca lo encarece.
/// </summary>
[Trait("Categoria", "Cloud")]
public sealed class UpstashTests
{
    private static readonly TimeSpan Vigencia = TimeSpan.FromSeconds(60);

    /// <summary>Entorno propio de estas pruebas: sus claves en Upstash no se mezclan con las de ningún otro entorno (R-10, P040).</summary>
    private const string EntornoDeLaPrueba = "nube-pruebas";

    // ---------- Funcionamiento ----------

    [FactDeUpstash]
    public async Task Dos_replicas_comparten_la_cache_distribuida_y_la_invalidacion_llega_a_Upstash()
    {
        var institucion = Guid.NewGuid();
        var etiqueta = $"nube:{Guid.NewGuid():N}";
        await using var a = Escenario.Crear();
        await using var b = Escenario.Crear();
        await using var c = Escenario.Crear();
        await using var d = Escenario.Crear();

        Assert.Equal("de A", await a.Cache.ObtenerOCrearAsync(institucion, "k", _ => ValueTask.FromResult("de A"), Vigencia));
        await Escenario.EsperarEscriturasAsync();

        // Otra réplica (memoria vacía) lee de Upstash: no ejecuta su fábrica.
        Assert.Equal("de A", await b.Cache.ObtenerOCrearAsync(institucion, "k", _ => ValueTask.FromResult("de B"), Vigencia));

        // Invalidada la clave, una réplica nueva ya no la encuentra en Upstash y la crea.
        await a.Cache.InvalidarAsync(institucion, "k");
        await Escenario.EsperarEscriturasAsync();
        Assert.Equal("de C", await c.Cache.ObtenerOCrearAsync(institucion, "k", _ => ValueTask.FromResult("de C"), Vigencia));

        // Lo mismo por etiqueta: una entrada creada antes de la invalidación deja de ser válida para una réplica nueva.
        await a.Cache.ObtenerOCrearAsync(institucion, "t", _ => ValueTask.FromResult("antes"), Vigencia, [etiqueta]);
        await Escenario.EsperarEscriturasAsync();
        await a.Cache.InvalidarEtiquetaAsync(etiqueta);
        await Escenario.EsperarEscriturasAsync();
        Assert.Equal("después", await d.Cache.ObtenerOCrearAsync(institucion, "t", _ => ValueTask.FromResult("después"), Vigencia, [etiqueta]));
    }

    [FactDeUpstash]
    public async Task Con_una_contrasena_incorrecta_la_cache_degrada_y_no_interrumpe_el_servicio()
    {
        var partes = ConfiguracionDeNube.Redis.Split(',')
            .Select(parte => parte.StartsWith("password=", StringComparison.OrdinalIgnoreCase) ? "password=incorrecta" : parte);
        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.AgregarCacheDeInstitucion(string.Join(',', partes), EntornoDeLaPrueba);
        await using var proveedor = servicios.BuildServiceProvider();
        var cache = proveedor.GetRequiredService<ICacheDeInstitucion>();

        var reloj = Stopwatch.StartNew();
        var valor = await cache.ObtenerOCrearAsync(Guid.NewGuid(), "k", _ => ValueTask.FromResult("de la base"), Vigencia);
        var segundo = await cache.ObtenerOCrearAsync(Guid.NewGuid(), "k", _ => ValueTask.FromResult("otra vez"), Vigencia);
        reloj.Stop();

        Assert.Equal("de la base", valor);
        Assert.Equal("otra vez", segundo); // otra institución: la entrada de la primera no se reutiliza
        Assert.True(reloj.Elapsed < TimeSpan.FromSeconds(30), $"La degradación tardó {reloj.Elapsed.TotalSeconds:F1} s.");
    }

    [FactDeUpstash]
    public async Task La_latencia_de_un_comando_hacia_Upstash_es_razonable()
    {
        await using var escenario = Escenario.Crear();
        var mux = await escenario.MultiplexorAsync();
        var baseDeDatos = mux.GetDatabase();
        await baseDeDatos.PingAsync();

        var tiempos = new List<double>();
        for (var i = 0; i < 10; i++)
        {
            tiempos.Add((await baseDeDatos.PingAsync()).TotalMilliseconds);
        }

        tiempos.Sort();
        // Desde un equipo lejano (Lima: unos 210 ms) el valor es mayor que el de producción (Azure East US 2, misma zona).
        Assert.True(tiempos[tiempos.Count / 2] < 2000, $"Mediana de {tiempos[tiempos.Count / 2]:F0} ms.");
    }

    // ---------- Consumo de comandos ----------

    [FactDeUpstash]
    public async Task Costo_en_comandos_de_cada_operacion_de_la_cache()
    {
        var institucion = Guid.NewGuid();
        var usuario = Guid.NewGuid();
        var etiquetas = new[] { ClavesDeCache.EtiquetaDeUsuario(usuario) };
        await using var a = Escenario.Crear();

        // Calentamiento: abre la conexión y deja vistas las etiquetas, que solo se consultan la primera vez en cada réplica.
        await a.Cache.ObtenerOCrearAsync(institucion, "calentamiento", _ => ValueTask.FromResult("x"), Vigencia, etiquetas);
        await Escenario.EsperarEscriturasAsync();

        var fallo = await a.MedirAsync(() => a.Cache.ObtenerOCrearAsync(institucion, "k", _ => ValueTask.FromResult("x"), Vigencia, etiquetas).AsTask());
        var aciertoEnMemoria = await a.MedirAsync(() => a.Cache.ObtenerOCrearAsync(institucion, "k", _ => ValueTask.FromResult("x"), Vigencia, etiquetas).AsTask());
        var soloMemoriaFallo = await a.MedirAsync(() => a.Cache.ObtenerOCrearAsync(institucion, "m", _ => ValueTask.FromResult("x"), Vigencia, soloEnMemoria: true).AsTask());
        var soloMemoriaAcierto = await a.MedirAsync(() => a.Cache.ObtenerOCrearAsync(institucion, "m", _ => ValueTask.FromResult("x"), Vigencia, soloEnMemoria: true).AsTask());
        var invalidarClave = await a.MedirAsync(() => a.Cache.InvalidarAsync(institucion, "k").AsTask());
        var invalidarEtiqueta = await a.MedirAsync(() => a.Cache.InvalidarEtiquetaAsync(etiquetas[0]).AsTask());

        // Acierto en Upstash desde otra réplica con la memoria vacía (ya conectada y con las etiquetas vistas).
        await a.Cache.ObtenerOCrearAsync(institucion, "compartida", _ => ValueTask.FromResult("x"), Vigencia, etiquetas);
        await Escenario.EsperarEscriturasAsync();
        await using var b = Escenario.Crear();
        await b.Cache.ObtenerOCrearAsync(institucion, "calentamiento-b", _ => ValueTask.FromResult("x"), Vigencia, etiquetas);
        await Escenario.EsperarEscriturasAsync();
        var aciertoEnUpstash = await b.MedirAsync(() => b.Cache.ObtenerOCrearAsync(institucion, "compartida", _ => ValueTask.FromResult("otro"), Vigencia, etiquetas).AsTask());

        // Presupuesto de R-23: medido el 2026-11-23 con HybridCache 10 y StackExchange.Redis.
        Assert.True(fallo <= 4, $"Fallo en memoria y en Upstash: {fallo} comandos (presupuesto 4).");
        Assert.True(aciertoEnMemoria == 0, $"Acierto en memoria: {aciertoEnMemoria} comandos (presupuesto 0).");
        Assert.True(soloMemoriaFallo == 0 && soloMemoriaAcierto == 0, $"Solo en memoria: {soloMemoriaFallo} y {soloMemoriaAcierto} comandos (presupuesto 0).");
        Assert.True(invalidarClave <= 1, $"Invalidar una clave: {invalidarClave} comandos (presupuesto 1).");
        Assert.True(invalidarEtiqueta <= 2, $"Invalidar una etiqueta: {invalidarEtiqueta} comandos (presupuesto 2).");
        Assert.True(aciertoEnUpstash <= 2, $"Acierto en Upstash con la memoria vacía: {aciertoEnUpstash} comandos (presupuesto 2).");
    }

    [FactDeUpstash]
    public async Task Una_replica_en_reposo_consume_un_comando_por_minuto_del_cliente()
    {
        await using var escenario = Escenario.Crear();
        await escenario.Cache.ObtenerOCrearAsync(Guid.NewGuid(), "k", _ => ValueTask.FromResult("x"), Vigencia);
        await Escenario.EsperarEscriturasAsync();

        var comandos = await escenario.MedirAsync(() => Task.Delay(TimeSpan.FromSeconds(70), TestContext.Current.CancellationToken));

        // El cliente envía un PING cada 60 s (KeepAlive por defecto): unos 43 200 comandos al mes por réplica encendida.
        Assert.True(comandos is >= 1 and <= 2, $"En 70 s de reposo se enviaron {comandos} comandos (se esperaba 1).");
    }

    // ---------- Apoyo ----------

    /// <summary>Una réplica simulada: su propio proveedor de servicios (memoria vacía) y su conexión a Upstash.</summary>
    private sealed class Escenario : IAsyncDisposable
    {
        private ServiceProvider _proveedor = null!;
        private Task<IConnectionMultiplexer>? _multiplexor;

        public ICacheDeInstitucion Cache { get; private set; } = null!;

        public static Escenario Crear()
        {
            var escenario = new Escenario();
            var servicios = new ServiceCollection();
            servicios.AddLogging();
            servicios.AgregarCacheDeInstitucion(ConfiguracionDeNube.Redis, EntornoDeLaPrueba);

            // Se conserva el multiplexor para leer sus contadores. Los tiempos de espera son holgados porque la prueba se
            // ejecuta desde un equipo lejano (ver la latencia en R-23); en producción rige CacheConfiguracion.
            servicios.Configure<RedisCacheOptions>(opciones => opciones.ConnectionMultiplexerFactory = () => escenario.MultiplexorAsync());
            escenario._proveedor = servicios.BuildServiceProvider();
            escenario.Cache = escenario._proveedor.GetRequiredService<ICacheDeInstitucion>();
            return escenario;
        }

        public Task<IConnectionMultiplexer> MultiplexorAsync() => _multiplexor ??= ConectarAsync();

        /// <summary>Operaciones enviadas por el cliente hasta ahora (aplicación y mantenimiento).</summary>
        public async Task<long> OperacionesAsync()
        {
            var contadores = (await MultiplexorAsync()).GetCounters();
            return contadores.Interactive.OperationCount + contadores.Subscription.OperationCount;
        }

        /// <summary>Comandos que envía <paramref name="accion"/>, esperando a que terminen las escrituras diferidas.</summary>
        public async Task<long> MedirAsync(Func<Task> accion)
        {
            var antes = await OperacionesAsync();
            await accion();
            await EsperarEscriturasAsync();
            return await OperacionesAsync() - antes;
        }

        /// <summary>HybridCache escribe en el nivel distribuido sin esperar: se da un margen antes de contar o leer desde otra réplica.</summary>
        public static Task EsperarEscriturasAsync() => Task.Delay(1500, TestContext.Current.CancellationToken);

        public async ValueTask DisposeAsync()
        {
            await _proveedor.DisposeAsync();
            if (_multiplexor is { IsCompletedSuccessfully: true })
            {
                await _multiplexor.Result.DisposeAsync();
            }
        }

        private static async Task<IConnectionMultiplexer> ConectarAsync()
        {
            var opciones = CacheConfiguracion.ConfigurarRedis(ConfiguracionDeNube.Redis);
            opciones.ConnectTimeout = 10000;
            opciones.AsyncTimeout = 5000;
            opciones.SyncTimeout = 5000;
            return await ConnectionMultiplexer.ConnectAsync(opciones);
        }
    }
}
