using System.Security.Cryptography;
using Hangfire;
using MesaPartes.Api.IntegrationTests.Aislamiento;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Mensajeria;
using MesaPartes.Infrastructure.Mensajeria.Falsos;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.TareasEnSegundoPlano;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Mensajeria;

/// <summary>
/// P025 (R-13, FR-035; Ley 31736): las alertas de la casilla no se pueden perder. Si el proceso muere entre confirmar el
/// mensaje y publicar su trabajo, el barrido recurrente lo vuelve a publicar por institución, con su contexto fijado, sin
/// que el mensaje se envíe dos veces.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class BarridoDeMensajesTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private static readonly InterceptorDeConexion InterceptorDeConexionCompartido = new();
    private static readonly InterceptorDeCifradoDeColumnas InterceptorDeCifrado = new();
    private static readonly InterceptorDeIndicesCiegos InterceptorDeIndices = new();

    private readonly string _nombreBase = "p025_" + Guid.NewGuid().ToString("N")[..16];
    private readonly Guid _institucionA = Guid.CreateVersion7();
    private readonly Guid _institucionB = Guid.CreateVersion7();
    private readonly RelojSimulado _reloj = new();
    private readonly BuzonDeMensajesFalsos _buzon = new();
    private readonly PublicadorGrabador _publicador = new();
    private readonly List<ServiceProvider> _proveedores = [];
    private ProveedorDeClavesDeInstitucion _claves = null!;

    public async ValueTask InitializeAsync()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        await EsquemaInicial.PrepararAsync(postgres, _nombreBase, cancelacion);
        await postgres.EjecutarEnBaseAsync(
            _nombreBase,
            $"""
            INSERT INTO instituciones (id, nombre, tipo, subdominio, estado, color_institucional, creada_en, actualizada_en)
            VALUES ('{_institucionA}', 'Institución A', 'publica', 'barrido-a', 'activa', '#1F3A5F', now(), now()),
                   ('{_institucionB}', 'Institución B', 'privada', 'barrido-b', 'desactivada', '#1F3A5F', now(), now());
            """,
            cancelacion);

        var opcionesDeClaves = new DbContextOptionsBuilder<ClavesDbContext>()
            .UseNpgsql(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Cifrado))
            .Options;
        _claves = new ProveedorDeClavesDeInstitucion(
            new RepositorioDeClaves(new PooledDbContextFactory<ClavesDbContext>(opcionesDeClaves)),
            new EnvolturaLocalDeClaveMaestra(RandomNumberGenerator.GetBytes(32)),
            _reloj);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var proveedor in _proveedores)
        {
            await proveedor.DisposeAsync();
        }

        await postgres.EliminarBaseAsync(_nombreBase);
    }

    // ---------- la caída entre confirmar y publicar ----------

    [Fact]
    public async Task Un_mensaje_confirmado_pero_sin_trabajo_se_vuelve_a_publicar_pasados_10_minutos_y_solo_una_vez()
    {
        var raiz = Construir(publicadorFalso: true);
        var id = await ConfirmarSinPublicarAsync(raiz, _institucionA); // «el proceso murió» antes de PublicarPendientesAsync

        Assert.Empty(_publicador.Publicados);
        _reloj.Avanzar(TimeSpan.FromMinutes(9));
        Assert.Equal(0, await BarrerAsync(raiz)); // aún es pronto: la publicación normal podría estar en curso
        Assert.Empty(_publicador.Publicados);

        _reloj.Avanzar(TimeSpan.FromMinutes(2));
        Assert.Equal(1, await BarrerAsync(raiz));
        Assert.Equal([(id, (Guid?)_institucionA)], _publicador.Publicados);
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM mensajes_salientes WHERE id = '{id}' AND publicado_en IS NOT NULL"));

        // Idempotente: otro barrido no lo vuelve a publicar.
        _reloj.Avanzar(TimeSpan.FromMinutes(5));
        Assert.Equal(0, await BarrerAsync(raiz));
        Assert.Single(_publicador.Publicados);
    }

    [Fact]
    public async Task El_barrido_recorre_cada_institucion_y_la_plataforma_con_su_contexto()
    {
        var raiz = Construir(publicadorFalso: true);
        var deA = await ConfirmarSinPublicarAsync(raiz, _institucionA);
        var deB = await ConfirmarSinPublicarAsync(raiz, _institucionB); // una institución desactivada también recibe sus alertas
        var dePlataforma = await ConfirmarSinPublicarAsync(raiz, null);

        _reloj.Avanzar(TimeSpan.FromMinutes(11));
        Assert.Equal(3, await BarrerAsync(raiz));

        Assert.Equivalent(
            new[] { (deA, (Guid?)_institucionA), (deB, (Guid?)_institucionB), (dePlataforma, (Guid?)null) },
            _publicador.Publicados);
    }

    [Fact]
    public async Task Un_mensaje_ya_publicado_enviado_o_fallido_no_se_reprograma()
    {
        var raiz = Construir(publicadorFalso: true);
        var publicado = await ConfirmarSinPublicarAsync(raiz, _institucionA);
        var enviado = await ConfirmarSinPublicarAsync(raiz, _institucionA);
        var fallido = await ConfirmarSinPublicarAsync(raiz, _institucionA);
        await postgres.EjecutarEnBaseAsync(
            _nombreBase,
            $"""
            UPDATE mensajes_salientes SET publicado_en = now() WHERE id = '{publicado}';
            UPDATE mensajes_salientes SET estado = 'enviado', enviado_en = now() WHERE id = '{enviado}';
            UPDATE mensajes_salientes SET estado = 'fallido' WHERE id = '{fallido}';
            """,
            TestContext.Current.CancellationToken);

        _reloj.Avanzar(TimeSpan.FromMinutes(30));

        Assert.Equal(0, await BarrerAsync(raiz));
        Assert.Empty(_publicador.Publicados);
    }

    [Fact]
    public async Task Si_publicar_falla_en_una_institucion_las_demas_se_procesan_y_la_fallida_se_reintenta_en_el_siguiente_barrido()
    {
        var raiz = Construir(publicadorFalso: true);
        var deA = await ConfirmarSinPublicarAsync(raiz, _institucionA);
        var deB = await ConfirmarSinPublicarAsync(raiz, _institucionB);
        _publicador.FallarPara = _institucionA;
        _reloj.Avanzar(TimeSpan.FromMinutes(11));

        Assert.Equal(1, await BarrerAsync(raiz));
        Assert.Equal([(deB, (Guid?)_institucionB)], _publicador.Publicados);

        _publicador.FallarPara = null;
        Assert.Equal(1, await BarrerAsync(raiz));
        Assert.Contains((deA, (Guid?)_institucionA), _publicador.Publicados);
    }

    // ---------- el envío nunca se repite ----------

    [Fact]
    public async Task Dos_trabajos_simultaneos_del_mismo_mensaje_lo_envian_una_sola_vez()
    {
        var puerta = new TaskCompletionSource();
        var enviador = new EnviadorLento(puerta.Task);
        var raiz = Construir(publicadorFalso: true, correo: enviador);
        var id = await ConfirmarSinPublicarAsync(raiz, _institucionA);

        var primero = EjecutarEnvioAsync(raiz, id, _institucionA); // toma el bloqueo y se queda enviando
        await enviador.EmpezoAsync;
        await EjecutarEnvioAsync(raiz, id, _institucionA); // el segundo trabajo se salta el mensaje bloqueado
        puerta.SetResult();
        await primero;

        Assert.Equal(1, enviador.Envios);
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM mensajes_salientes WHERE id = '{id}' AND estado = 'enviado' AND intentos = 1"));
    }

    [Fact]
    public async Task Un_trabajo_repetido_despues_del_envio_no_lo_envia_otra_vez()
    {
        var raiz = Construir(publicadorFalso: true);
        var id = await ConfirmarSinPublicarAsync(raiz, _institucionA);

        await EjecutarEnvioAsync(raiz, id, _institucionA);
        await EjecutarEnvioAsync(raiz, id, _institucionA);

        Assert.Single(_buzon.Mensajes);
    }

    [Fact]
    public async Task De_punta_a_punta_con_Hangfire_el_barrido_recupera_el_mensaje_y_se_envia_una_sola_vez()
    {
        var raiz = Construir(publicadorFalso: false, conServidor: true);
        var id = await ConfirmarSinPublicarAsync(raiz, _institucionA);
        _reloj.Avanzar(TimeSpan.FromMinutes(11));

        Assert.Equal(1, await BarrerAsync(raiz));
        await EsperarAsync(
            async () => await ContarAsync($"SELECT count(*) FROM mensajes_salientes WHERE id = '{id}' AND estado = 'enviado'") == 1,
            "El servidor de Hangfire no envió el mensaje recuperado.");

        Assert.Equal(0, await BarrerAsync(raiz));
        await Task.Delay(500, TestContext.Current.CancellationToken);
        Assert.Single(_buzon.Mensajes);
    }

    // ---------- el trabajo recurrente ----------

    [Fact]
    public async Task El_barrido_queda_registrado_como_trabajo_recurrente_cada_5_minutos_sin_argumentos()
    {
        Construir(publicadorFalso: false, conServidor: false);
        var raiz = _proveedores[^1];

        BarridoDeMensajesJob.Registrar(raiz.GetRequiredService<IRecurringJobManager>());

        var almacen = raiz.GetRequiredService<JobStorage>();
        using var conexion = almacen.GetConnection();
        var registrados = conexion.GetAllItemsFromSet("recurring-jobs");
        Assert.Contains(BarridoDeMensajesJob.IdentificadorRecurrente, registrados);
        var datos = conexion.GetAllEntriesFromHash($"recurring-job:{BarridoDeMensajesJob.IdentificadorRecurrente}");
        Assert.Equal("*/5 * * * *", datos["Cron"]);
        Assert.DoesNotContain("destinatario", datos["Job"], StringComparison.OrdinalIgnoreCase);
        await Task.CompletedTask;
    }

    // ---------- Apoyo ----------

    private ServiceProvider Construir(bool publicadorFalso, bool conServidor = false, IEnviadorDeCorreo? correo = null)
    {
        var servicios = new ServiceCollection();
        servicios.AddLogging(registro => registro.SetMinimumLevel(LogLevel.Critical));
        servicios.AddSingleton<IReloj>(_reloj);
        servicios.AddSingleton<IProveedorDeClaves>(_claves);
        servicios.AddSingleton(_claves);
        servicios.AddSingleton(_buzon);
        servicios.AddScoped<ContextoDeInstitucion>();
        servicios.AddScoped<IContextoDeInstitucion>(p => p.GetRequiredService<ContextoDeInstitucion>());
        servicios.AddScoped<IFijadorDeContexto>(p => p.GetRequiredService<ContextoDeInstitucion>());
        servicios.AddScoped<ProtectorDeDatos>();
        servicios.AddScoped<IProtectorDeDatos>(p => p.GetRequiredService<ProtectorDeDatos>());
        servicios.AddScoped<CalculadorDeIndiceCiego>();
        servicios.AddDbContext<MesaPartesDbContext>(opciones => opciones
            .UseNpgsql(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Aplicacion))
            .AddInterceptors(InterceptorDeConexionCompartido, InterceptorDeCifrado, InterceptorDeIndices));
        servicios.AgregarMensajeria(usarAdaptadoresFalsos: true, registrarPublicadorDeHangfire: !publicadorFalso);
        if (publicadorFalso)
        {
            servicios.AddSingleton<IPublicadorDeEnvios>(_publicador);
        }
        else
        {
            servicios.AgregarTareasEnSegundoPlano(
                postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Hangfire), iniciarServidor: conServidor);
        }

        if (correo is not null)
        {
            servicios.AddSingleton(correo);
        }

        var proveedor = servicios.BuildServiceProvider();
        _proveedores.Add(proveedor);
        if (conServidor)
        {
            foreach (var servicio in proveedor.GetServices<IHostedService>())
            {
                servicio.StartAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult();
            }
        }

        return proveedor;
    }

    /// <summary>Guarda el mensaje y no publica el trabajo: simula la caída entre confirmar y publicar.</summary>
    private static async Task<Guid> ConfirmarSinPublicarAsync(ServiceProvider raiz, Guid? institucion)
    {
        await using var ambito = raiz.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoDeInstitucion>();
        if (institucion is { } id)
        {
            contexto.FijarInstitucion(id);
        }
        else
        {
            contexto.FijarPlataforma();
        }

        var bandeja = ambito.ServiceProvider.GetRequiredService<IBandejaDeSalida>();
        var mensaje = bandeja.Encolar(
            CanalDeMensaje.Correo, PlantillasDeMensajes.CodigoDeVerificacion, "rosa@ejemplo.pe",
            new Dictionary<string, string> { ["codigo"] = "482913", ["minutos"] = "10" });
        await ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>().SaveChangesAsync(TestContext.Current.CancellationToken);
        return mensaje;
    }

    private static async Task<int> BarrerAsync(ServiceProvider raiz)
    {
        await using var ambito = raiz.CreateAsyncScope();
        return await ambito.ServiceProvider.GetRequiredService<BarridoDeMensajesJob>()
            .ReprogramarPendientesAsync(TestContext.Current.CancellationToken);
    }

    private static async Task EjecutarEnvioAsync(ServiceProvider raiz, Guid id, Guid? institucion)
    {
        await using var ambito = raiz.CreateAsyncScope();
        await ambito.ServiceProvider.GetRequiredService<EnvioDeMensajesJob>()
            .EnviarAsync(id, institucion, TestContext.Current.CancellationToken);
    }

    private static async Task EsperarAsync(Func<Task<bool>> condicion, string mensaje)
    {
        for (var intento = 0; intento < 100; intento++)
        {
            if (await condicion())
            {
                return;
            }

            await Task.Delay(200, TestContext.Current.CancellationToken);
        }

        Assert.Fail(mensaje);
    }

    private async Task<long> ContarAsync(string sql)
    {
        await using var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Propietario));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using var comando = new NpgsqlCommand(sql, conexion);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    private sealed class PublicadorGrabador : IPublicadorDeEnvios
    {
        public List<(Guid MensajeId, Guid? InstitucionId)> Publicados { get; } = [];

        public Guid? FallarPara { get; set; }

        public void Publicar(Guid mensajeId, Guid? institucionId)
        {
            if (FallarPara is { } id && id == institucionId)
            {
                throw new InvalidOperationException("Fallo simulado al publicar.");
            }

            Publicados.Add((mensajeId, institucionId));
        }
    }

    private sealed class EnviadorLento(Task puerta) : IEnviadorDeCorreo
    {
        private readonly TaskCompletionSource _empezo = new();
        private int _envios;

        public Task EmpezoAsync => _empezo.Task;

        public int Envios => _envios;

        public async Task EnviarAsync(MensajeDeCorreo mensaje, CancellationToken cancelacion)
        {
            Interlocked.Increment(ref _envios);
            _empezo.TrySetResult();
            await puerta;
        }
    }
}
