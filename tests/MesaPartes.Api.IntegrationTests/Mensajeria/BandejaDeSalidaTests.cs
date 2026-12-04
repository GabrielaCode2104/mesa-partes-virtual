using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Hangfire;
using Hangfire.PostgreSql;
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
using MesaPartes.Infrastructure.Persistencia.Entidades;
using MesaPartes.Infrastructure.TareasEnSegundoPlano;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Mensajeria;

/// <summary>
/// T051 (FR-035, R-08, R-13) con PostgreSQL real y Hangfire: el mensaje se guarda en la misma transacción del cambio, el
/// trabajo lo envía con reintentos y retroceso exponencial, los argumentos del trabajo solo llevan identificadores, el
/// destinatario y los parámetros quedan cifrados y los adaptadores falsos capturan el mensaje. Fallan hasta que T052 y T053
/// creen la bandeja de salida, el trabajo y los adaptadores.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class BandejaDeSalidaTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Correo = "rosa.quispe@ejemplo.pe";
    private const string Codigo = "482913";

    private static readonly InterceptorDeConexion InterceptorDeConexionCompartido = new();
    private static readonly InterceptorDeCifradoDeColumnas InterceptorDeCifrado = new();
    private static readonly InterceptorDeIndicesCiegos InterceptorDeIndices = new();

    private readonly string _nombreBase = "t051_" + Guid.NewGuid().ToString("N")[..16];
    private readonly Guid _institucion = Guid.CreateVersion7();
    private readonly RelojSimulado _reloj = new();
    private readonly BuzonDeMensajesFalsos _buzon = new();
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
            VALUES ('{_institucion}', 'Institución de mensajes', 'publica', 'mensajeria', 'activa', '#1F3A5F', now(), now());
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

    // ---------- misma transacción ----------

    [Fact]
    public async Task El_mensaje_se_guarda_en_la_misma_transaccion_del_cambio_y_se_descarta_con_el_rollback()
    {
        await using var ambito = Abrir();
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var bandeja = ambito.ServiceProvider.GetRequiredService<IBandejaDeSalida>();

        await using (var transaccion = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken))
        {
            bandeja.Encolar(CanalDeMensaje.Correo, PlantillasDeMensajes.CodigoDeVerificacion, Correo, Parametros());
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            await transaccion.RollbackAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(0, await ContarAsync("SELECT count(*) FROM mensajes_salientes"));

        bandeja.Encolar(CanalDeMensaje.Correo, PlantillasDeMensajes.CodigoDeVerificacion, Correo, Parametros());
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, await ContarAsync("SELECT count(*) FROM mensajes_salientes WHERE estado = 'pendiente' AND intentos = 0"));
    }

    [Fact]
    public async Task Encolar_no_publica_el_trabajo_hasta_confirmar_el_cambio()
    {
        var publicador = new PublicadorDeEnviosSimulado();
        await using var ambito = Abrir(publicador);
        var bandeja = ambito.ServiceProvider.GetRequiredService<IBandejaDeSalida>();
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();

        var id = bandeja.Encolar(CanalDeMensaje.Sms, PlantillasDeMensajes.CodigoDeVerificacion, "987654321", Parametros());
        Assert.Empty(publicador.Publicados);

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        await bandeja.PublicarPendientesAsync(TestContext.Current.CancellationToken);

        Assert.Equal([(id, (Guid?)_institucion)], publicador.Publicados);
    }

    // ---------- datos cifrados ----------

    [Fact]
    public async Task El_destinatario_y_los_parametros_quedan_cifrados_en_la_base()
    {
        await EncolarYGuardarAsync();

        await using var conexion = await AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand("SELECT destinatario, parametros FROM mensajes_salientes", conexion);
        await using var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        Assert.True(await lector.ReadAsync(TestContext.Current.CancellationToken));
        var destinatario = (byte[])lector[0];
        var parametros = (byte[])lector[1];

        Assert.False(Contiene(destinatario, Correo));
        Assert.False(Contiene(parametros, Codigo));
        Assert.False(Contiene(parametros, "codigo"));
    }

    // ---------- el trabajo envía con reintentos ----------

    [Fact]
    public async Task El_trabajo_envia_el_mensaje_por_el_canal_correcto_y_lo_marca_como_enviado()
    {
        _reloj.Fijar(new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero));
        var id = await EncolarYGuardarAsync();

        await EjecutarTrabajoAsync(id);

        Assert.Equal(1, await ContarAsync(
            $"SELECT count(*) FROM mensajes_salientes WHERE id = '{id}' AND estado = 'enviado' AND intentos = 1 AND enviado_en IS NOT NULL"));
        var capturado = Assert.Single(_buzon.Mensajes);
        Assert.Equal(CanalDeMensaje.Correo, capturado.Canal);
    }

    [Fact]
    public async Task El_trabajo_es_idempotente_un_mensaje_ya_enviado_no_se_vuelve_a_enviar()
    {
        var id = await EncolarYGuardarAsync();

        await EjecutarTrabajoAsync(id);
        await EjecutarTrabajoAsync(id);

        Assert.Single(_buzon.Mensajes);
        Assert.Equal(1, await ContarAsync($"SELECT intentos FROM mensajes_salientes WHERE id = '{id}'"));
    }

    // ---------- los parámetros (código, enlace con token) no sobreviven al envío ----------

    [Fact]
    public async Task Tras_enviar_con_exito_los_parametros_se_borran_y_el_destinatario_sigue_cifrado()
    {
        var id = await EncolarYGuardarAsync();
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM mensajes_salientes WHERE id = '{id}' AND parametros IS NOT NULL"));

        await EjecutarTrabajoAsync(id);

        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM mensajes_salientes WHERE id = '{id}' AND estado = 'enviado' AND parametros IS NULL"));
        await using var conexion = await AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand($"SELECT destinatario FROM mensajes_salientes WHERE id = '{id}'", conexion);
        var destinatario = (byte[])(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
        Assert.False(Contiene(destinatario, Correo));
    }

    [Fact]
    public async Task Mientras_el_mensaje_se_reintenta_conserva_sus_parametros_cifrados_para_poder_enviarlo()
    {
        var id = await EncolarYGuardarAsync();
        var fallos = new EnviadorDeCorreoQueFalla(fallosAntesDeExito: 1);

        await Assert.ThrowsAsync<InvalidOperationException>(() => EjecutarTrabajoAsync(id, fallos));

        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM mensajes_salientes WHERE id = '{id}' AND estado = 'pendiente' AND parametros IS NOT NULL"));
        await EjecutarTrabajoAsync(id, fallos);
        Assert.Equal(1, fallos.Enviados);
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM mensajes_salientes WHERE id = '{id}' AND estado = 'enviado' AND parametros IS NULL"));
    }

    [Fact]
    public async Task Al_quedar_fallido_el_mensaje_tambien_se_borran_los_parametros()
    {
        var id = await EncolarYGuardarAsync();
        var fallos = new EnviadorDeCorreoQueFalla(fallosAntesDeExito: int.MaxValue);
        for (var intento = 1; intento < EnvioDeMensajesJob.MaximoDeIntentos; intento++)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => EjecutarTrabajoAsync(id, fallos));
        }

        await EjecutarTrabajoAsync(id, fallos);

        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM mensajes_salientes WHERE id = '{id}' AND estado = 'fallido' AND parametros IS NULL"));
    }

    [Fact]
    public async Task Si_el_envio_falla_el_trabajo_lanza_excepcion_para_que_Hangfire_reintente_y_cuenta_los_intentos()
    {
        var id = await EncolarYGuardarAsync();
        var fallos = new EnviadorDeCorreoQueFalla(fallosAntesDeExito: 2);

        await Assert.ThrowsAsync<InvalidOperationException>(() => EjecutarTrabajoAsync(id, fallos));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM mensajes_salientes WHERE id = '{id}' AND estado = 'pendiente' AND intentos = 1"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => EjecutarTrabajoAsync(id, fallos));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM mensajes_salientes WHERE id = '{id}' AND estado = 'pendiente' AND intentos = 2"));

        await EjecutarTrabajoAsync(id, fallos);
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM mensajes_salientes WHERE id = '{id}' AND estado = 'enviado' AND intentos = 3"));
        Assert.Equal(1, fallos.Enviados);
    }

    [Fact]
    public async Task Al_agotar_los_intentos_el_mensaje_queda_fallido_y_el_trabajo_no_se_reintenta_mas()
    {
        var id = await EncolarYGuardarAsync();
        var fallos = new EnviadorDeCorreoQueFalla(fallosAntesDeExito: int.MaxValue);

        for (var intento = 1; intento < EnvioDeMensajesJob.MaximoDeIntentos; intento++)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => EjecutarTrabajoAsync(id, fallos));
        }

        await EjecutarTrabajoAsync(id, fallos); // el último intento no lanza: Hangfire ya no reintenta

        Assert.Equal(1, await ContarAsync(
            $"SELECT count(*) FROM mensajes_salientes WHERE id = '{id}' AND estado = 'fallido' AND intentos = {EnvioDeMensajesJob.MaximoDeIntentos}"));
        await EjecutarTrabajoAsync(id, fallos); // un mensaje fallido no se reenvía
        Assert.Equal(0, fallos.Enviados);
    }

    [Fact]
    public void Los_retrasos_entre_reintentos_crecen_de_forma_exponencial()
    {
        var retrasos = EnvioDeMensajesJob.RetrasosEnSegundos;

        Assert.Equal(EnvioDeMensajesJob.MaximoDeIntentos - 1, retrasos.Count);
        for (var i = 1; i < retrasos.Count; i++)
        {
            Assert.True(retrasos[i] >= retrasos[i - 1] * 2, $"El retraso {i} no es al menos el doble del anterior.");
        }
    }

    // ---------- argumentos del trabajo ----------

    [Fact]
    public void Los_argumentos_del_trabajo_solo_son_identificadores()
    {
        var metodo = typeof(EnvioDeMensajesJob).GetMethod(nameof(EnvioDeMensajesJob.EnviarAsync))!;

        Assert.All(
            metodo.GetParameters(),
            parametro => Assert.Contains(
                parametro.ParameterType, new[] { typeof(Guid), typeof(Guid?), typeof(CancellationToken) }));
    }

    [Fact]
    public async Task Hangfire_guarda_solo_identificadores_y_un_servidor_con_el_rol_de_Hangfire_envia_el_mensaje()
    {
        var id = await EncolarYGuardarAsync(publicar: true, conHangfire: true);

        await EsperarAsync(
            async () => await ContarAsync($"SELECT count(*) FROM mensajes_salientes WHERE id = '{id}' AND estado = 'enviado'") == 1,
            "El servidor de Hangfire no envió el mensaje.");

        await using var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Propietario));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using var comando = new NpgsqlCommand("SELECT string_agg(invocationdata::text || arguments::text, ' ') FROM hangfire.job", conexion);
        var guardado = (string)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;

        Assert.Contains(id.ToString(), guardado, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Correo, guardado, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Codigo, guardado, StringComparison.Ordinal);
        Assert.Single(_buzon.Mensajes);
    }

    // ---------- adaptadores falsos ----------

    [Fact]
    public async Task Los_adaptadores_falsos_capturan_el_mensaje_con_el_texto_renderizado_en_espanol()
    {
        var idCorreo = await EncolarYGuardarAsync();
        var idSms = await EncolarYGuardarAsync(CanalDeMensaje.Sms, "987654321");

        await EjecutarTrabajoAsync(idCorreo);
        await EjecutarTrabajoAsync(idSms);

        var correo = Assert.Single(_buzon.Mensajes, m => m.Canal == CanalDeMensaje.Correo);
        var sms = Assert.Single(_buzon.Mensajes, m => m.Canal == CanalDeMensaje.Sms);
        Assert.Equal(Correo, correo.Destinatario);
        Assert.Contains(Codigo, correo.Texto, StringComparison.Ordinal);
        Assert.Equal("987654321", sms.Destinatario);
        Assert.Contains(Codigo, sms.Texto, StringComparison.Ordinal);
    }

    // ---------- Apoyo ----------

    private static Dictionary<string, string> Parametros() => new() { ["codigo"] = Codigo, ["minutos"] = "10" };

    private async Task<Guid> EncolarYGuardarAsync(
        CanalDeMensaje canal = CanalDeMensaje.Correo, string? destinatario = null, bool publicar = false, bool conHangfire = false)
    {
        await using var ambito = Abrir(conHangfire: conHangfire);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var bandeja = ambito.ServiceProvider.GetRequiredService<IBandejaDeSalida>();
        var id = bandeja.Encolar(canal, PlantillasDeMensajes.CodigoDeVerificacion, destinatario ?? Correo, Parametros());
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        if (publicar)
        {
            await bandeja.PublicarPendientesAsync(TestContext.Current.CancellationToken);
        }

        return id;
    }

    /// <summary>Ejecuta el trabajo como lo haría Hangfire: en un ámbito nuevo, sin institución fijada de antemano.</summary>
    private async Task EjecutarTrabajoAsync(Guid id, IEnviadorDeCorreo? correo = null)
    {
        await using var ambito = Abrir(fijarInstitucion: false, correo: correo);
        var trabajo = ambito.ServiceProvider.GetRequiredService<EnvioDeMensajesJob>();
        await trabajo.EnviarAsync(id, _institucion, TestContext.Current.CancellationToken);
    }

    private AsyncServiceScope Abrir(
        IPublicadorDeEnvios? publicador = null, bool fijarInstitucion = true, IEnviadorDeCorreo? correo = null, bool conHangfire = false)
    {
        var servicios = new ServiceCollection();
        servicios.AddLogging(registro => registro.SetMinimumLevel(LogLevel.Warning));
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
        servicios.AgregarMensajeria(usarAdaptadoresFalsos: true, registrarPublicadorDeHangfire: publicador is null);
        if (publicador is not null)
        {
            servicios.AddSingleton(publicador);
        }

        if (correo is not null)
        {
            servicios.AddSingleton(correo);
        }

        if (conHangfire)
        {
            servicios.AgregarTareasEnSegundoPlano(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Hangfire), iniciarServidor: true);
        }
        else if (publicador is null)
        {
            // Sin servidor de Hangfire: el publicador real solo necesita el almacenamiento.
            servicios.AgregarTareasEnSegundoPlano(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Hangfire), iniciarServidor: false);
        }

        var proveedor = servicios.BuildServiceProvider();
        _proveedores.Add(proveedor);
        if (conHangfire)
        {
            foreach (var servicio in proveedor.GetServices<IHostedService>())
            {
                servicio.StartAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult();
            }
        }

        var ambito = proveedor.CreateAsyncScope();
        if (fijarInstitucion)
        {
            ambito.ServiceProvider.GetRequiredService<ContextoDeInstitucion>().FijarInstitucion(_institucion);
        }

        return ambito;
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

    private async Task<NpgsqlConnection> AbrirComoPropietarioAsync()
    {
        var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Propietario));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        return conexion;
    }

    private async Task<long> ContarAsync(string sql)
    {
        await using var conexion = await AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand(sql, conexion);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static bool Contiene(byte[] datos, string texto) => datos.AsSpan().IndexOf(Encoding.UTF8.GetBytes(texto)) >= 0;

    private sealed class PublicadorDeEnviosSimulado : IPublicadorDeEnvios
    {
        public List<(Guid MensajeId, Guid? InstitucionId)> Publicados { get; } = [];

        public void Publicar(Guid mensajeId, Guid? institucionId) => Publicados.Add((mensajeId, institucionId));
    }

    private sealed class EnviadorDeCorreoQueFalla(int fallosAntesDeExito) : IEnviadorDeCorreo
    {
        private int _fallos;

        public int Enviados { get; private set; }

        public Task EnviarAsync(MensajeDeCorreo mensaje, CancellationToken cancelacion)
        {
            if (_fallos < fallosAntesDeExito)
            {
                _fallos++;
                throw new InvalidOperationException("Fallo simulado del proveedor de correo.");
            }

            Enviados++;
            return Task.CompletedTask;
        }
    }
}
