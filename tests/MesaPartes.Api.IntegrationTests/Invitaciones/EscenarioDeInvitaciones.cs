using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using MesaPartes.Api.IntegrationTests.Aislamiento;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Identidad;
using MesaPartes.Infrastructure.Mensajeria.Falsos;
using MesaPartes.Infrastructure.TareasEnSegundoPlano;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Invitaciones;

/// <summary>
/// Apoyo de las pruebas de invitaciones (T064): la API real arrancada con <c>WebApplicationFactory</c> sobre PostgreSQL real,
/// con reloj simulado, adaptadores falsos de correo y SMS y un publicador de trabajos que solo anota. Los mensajes se envían
/// ejecutando el trabajo de envío a mano, de modo que la prueba lee los códigos y enlaces del buzón de desarrollo.
/// </summary>
internal sealed partial class EscenarioDeInvitaciones : IAsyncDisposable
{
    public const string Secreto = "secreto-de-origen-de-prueba-que-no-es-real";
    public const string Dominio = "mesadepartesvirtual.win";
    public const string Contrasena = "frase-larga-de-prueba-2026";

    private readonly AccesorioPostgres _postgres;
    private readonly string _nombreBase = "t064_" + Guid.NewGuid().ToString("N")[..16];
    private readonly WebApplicationFactory<Program> _fabrica;

    private EscenarioDeInvitaciones(
        AccesorioPostgres postgres, Guid institucionA, Guid institucionB, Action<IDictionary<string, string>>? ajustes, RegistrosCapturados? registros)
    {
        _postgres = postgres;
        InstitucionA = institucionA;
        InstitucionB = institucionB;
        var configuracion = new Dictionary<string, string>
        {
            ["ConnectionStrings:Aplicacion"] = postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Aplicacion),
            ["ConnectionStrings:Cifrado"] = postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Cifrado),
            ["Cifrado:ClaveMaestraLocal"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["Auditoria:ClaveHuella"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["Worker:SecretoOrigen"] = Secreto,
            ["Plataforma:DominioBase"] = Dominio,
        };
        ajustes?.Invoke(configuracion);
        _fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(constructor =>
        {
            constructor.UseEnvironment("Development");
            constructor.Aislar();
            foreach (var (clave, valor) in configuracion)
            {
                constructor.UseSetting(clave, valor);
            }

            constructor.ConfigureServices(servicios =>
            {
                servicios.AddSingleton<IReloj>(Reloj);
                servicios.AddSingleton<IPublicadorDeEnvios>(Publicador);
            });

            // T265: captura opcional de todos los registros, con el nivel más detallado y sin los filtros de la configuración.
            if (registros is not null)
            {
                // La regla propia del proveedor gana a las generales de appsettings (Logging:LogLevel).
                constructor.ConfigureLogging(registro => registro
                    .AddProvider(registros)
                    .AddFilter<RegistrosCapturados>(null, LogLevel.Trace));
            }
        });
        Cliente = _fabrica.CreateClient();
    }

    public Guid InstitucionA { get; }

    public Guid InstitucionB { get; }

    /// <summary>Cuenta de la institución A que figura como creadora de las invitaciones.</summary>
    public Guid CreadorDeInvitaciones { get; } = Guid.CreateVersion7();

    public RelojSimulado Reloj { get; } = new(new DateTimeOffset(2026, 12, 1, 12, 0, 5, TimeSpan.Zero));

    public PublicadorGrabador Publicador { get; } = new();

    public HttpClient Cliente { get; }

    public BuzonDeMensajesFalsos Buzon => _fabrica.Services.GetRequiredService<BuzonDeMensajesFalsos>();

    public IServiceProvider Servicios => _fabrica.Services;

    public static async Task<EscenarioDeInvitaciones> CrearAsync(
        AccesorioPostgres postgres, Action<IDictionary<string, string>>? ajustes = null, RegistrosCapturados? registros = null)
    {
        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();
        var escenario = new EscenarioDeInvitaciones(postgres, a, b, ajustes, registros);
        var cancelacion = TestContext.Current.CancellationToken;
        await EsquemaInicial.PrepararAsync(postgres, escenario._nombreBase, cancelacion);
        await postgres.EjecutarEnBaseAsync(
            escenario._nombreBase,
            $"""
            INSERT INTO instituciones (id, nombre, tipo, subdominio, estado, color_institucional, creada_en, actualizada_en)
            VALUES ('{a}', 'Colegio Los Andes', 'privada', 'invita-a', 'activa', '#1F3A5F', now(), now()),
                   ('{b}', 'Colegio del Sol', 'publica', 'invita-b', 'activa', '#1F3A5F', now(), now());
            """,
            cancelacion);

        // Quien crea las invitaciones es una cuenta de la institución (clave foránea creada_por).
        await postgres.EjecutarEnBaseAsync(
            escenario._nombreBase,
            $"""
            SET session_replication_role = replica;
            INSERT INTO usuarios (id, institucion_id, dni_idx, correo_idx, dni, nombres, correo, celular, correo_verificado,
                celular_verificado, segundo_factor_activo, intentos_fallidos, estado, es_superadministrador, creado_en)
            VALUES ('{escenario.CreadorDeInvitaciones}', '{a}', 'dni-creador', 'c-creador', '\x01', '\x02', '\x03', '\x04', true, true, true, 0,
                'activo', false, now());
            """,
            cancelacion);
        return escenario;
    }

    public async ValueTask DisposeAsync()
    {
        Cliente.Dispose();
        await _fabrica.DisposeAsync();
        await _postgres.EliminarBaseAsync(_nombreBase);
    }

    /// <summary>Ámbito con el contexto de la institución (o de la plataforma si es nula) ya fijado.</summary>
    public AsyncServiceScope Ambito(Guid? institucion)
    {
        var ambito = _fabrica.Services.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoDeInstitucion>();
        if (institucion is { } id)
        {
            contexto.FijarInstitucion(id);
        }
        else
        {
            contexto.FijarPlataforma();
        }

        return ambito;
    }

    public async Task<HttpResponseMessage> PedirAsync(
        HttpMethod metodo, string ruta, string subdominio, object? cuerpo = null, string? cookie = null)
    {
        using var solicitud = new HttpRequestMessage(metodo, ruta);
        solicitud.Headers.Add("X-Forwarded-Host", $"{subdominio}.{Dominio}");
        solicitud.Headers.Add("X-Origin-Secret", Secreto);
        solicitud.Headers.Add("X-Requested-With", "mpv");
        if (cookie is not null)
        {
            solicitud.Headers.Add("Cookie", $"__Host-mpv_sesion={cookie}");
        }

        if (cuerpo is not null)
        {
            solicitud.Content = JsonContent.Create(cuerpo);
        }

        return await Cliente.SendAsync(solicitud, TestContext.Current.CancellationToken);
    }

    /// <summary>Ejecuta el comando de configuración inicial (T065) con la configuración de correos indicada.</summary>
    public Task<Resultado> ConfigurarPlataformaAsync(string correos)
        => MesaPartes.Api.ArranqueDePlataforma.EjecutarAsync(_fabrica.Services, correos, TestContext.Current.CancellationToken);

    /// <summary>Ejecuta los trabajos de envío que el publicador anotó, como lo haría el servidor de trabajos.</summary>
    public async Task EnviarMensajesPendientesAsync()
    {
        foreach (var (mensajeId, institucion) in Publicador.Tomar())
        {
            await using var ambito = _fabrica.Services.CreateAsyncScope();
            await ambito.ServiceProvider.GetRequiredService<EnvioDeMensajesJob>()
                .EnviarAsync(mensajeId, institucion, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Último código de 6 dígitos enviado por el canal (después de enviar los mensajes pendientes).</summary>
    public async Task<string> UltimoCodigoAsync(CanalDeMensaje canal)
    {
        await EnviarMensajesPendientesAsync();
        var mensaje = Buzon.Mensajes.Last(m => m.Canal == canal);
        return Regex.Match(mensaje.Texto, @"\b\d{6}\b").Value;
    }

    /// <summary>Token del último enlace enviado a un correo (el fragmento <c>#token=...</c>).</summary>
    public async Task<string> TokenEnviadoAAsync(string correo)
    {
        await EnviarMensajesPendientesAsync();
        var mensaje = Buzon.Mensajes.Last(m => m.Canal == CanalDeMensaje.Correo && m.Destinatario == correo);
        return Regex.Match(mensaje.Texto, @"#token=([A-Za-z0-9_\-]+)").Groups[1].Value;
    }

    /// <summary>Crea una invitación de personal en la institución y devuelve su token (leído del correo enviado).</summary>
    public async Task<string> CrearInvitacionAsync(Guid institucion, string rol, string nombres, string correo)
    {
        await using var ambito = Ambito(institucion);
        var creada = await ambito.ServiceProvider.GetRequiredService<Application.Administracion.IInvitaciones>()
            .CrearAsync(new Application.Administracion.NuevaInvitacion(rol, nombres, correo, null, CreadorDeInvitaciones), TestContext.Current.CancellationToken);
        Assert.True(creada.EsExito, creada.Error?.Codigo);
        return creada.Valor.Token;
    }

    /// <summary>Crea una cuenta de administrado en la institución (para probar el DNI duplicado).</summary>
    public async Task<Guid> CrearUsuarioAsync(Guid institucion, string dni, string correo)
    {
        await using var ambito = Ambito(institucion);
        var indices = ambito.ServiceProvider.GetRequiredService<CalculadorDeIndiceCiego>();
        var usuario = new Usuario
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = institucion,
            UserName = indices.DeDni(dni),
            CorreoIdx = indices.DeCorreo(correo),
            Dni = dni,
            Correo = correo,
            Celular = "911111111",
            Nombres = "Cuenta Existente",
            CorreoVerificado = true,
            CelularVerificado = true,
            CreadoEn = Reloj.AhoraUtc,
        };
        var resultado = await ambito.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<Usuario>>()
            .CreateAsync(usuario, Contrasena);
        Assert.True(resultado.Succeeded);
        return usuario.Id;
    }

    public async Task<NpgsqlConnection> AbrirComoPropietarioAsync()
    {
        var conexion = new NpgsqlConnection(_postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Propietario));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        return conexion;
    }

    public async Task<NpgsqlConnection> AbrirComoAplicacionAsync(string contexto, Guid? institucion)
    {
        var conexion = new NpgsqlConnection(_postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Aplicacion));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using var comando = new NpgsqlCommand(
            "SELECT set_config('app.contexto', @c, false), set_config('app.institucion_id', @i, false)", conexion);
        comando.Parameters.AddWithValue("c", contexto);
        comando.Parameters.AddWithValue("i", institucion?.ToString("D") ?? string.Empty);
        await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        return conexion;
    }

    private static readonly string[] PoliticasDeLimite = ["InicioDeSesionPorMinuto", "RegistroPorMinuto", "RecuperacionPorMinuto", "CodigosPorMinuto"];

    /// <summary>Sube los cupos del limitador de solicitudes para las pruebas que hacen muchas llamadas desde la misma IP.</summary>
    public static void SubirLimites(IDictionary<string, string> configuracion)
    {
        foreach (var limite in PoliticasDeLimite)
        {
            configuracion[$"Limites:{limite}"] = "100000";
        }
    }

    /// <summary>Conexión del rol de aplicación tal como sale del grupo de conexiones, sin fijar ninguna variable de contexto.</summary>
    public async Task<NpgsqlConnection> AbrirComoAplicacionSinContextoAsync()
    {
        var conexion = new NpgsqlConnection(_postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Aplicacion));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        return conexion;
    }

    public async Task<long> ContarAsync(string sql)
    {
        await using var conexion = await AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand(sql, conexion);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    public Task EjecutarComoPropietarioAsync(string sql)
        => _postgres.EjecutarEnBaseAsync(_nombreBase, sql, TestContext.Current.CancellationToken);

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage respuesta)
    {
        using var documento = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return documento.RootElement.Clone();
    }

    public static string CookieDe(HttpResponseMessage respuesta)
    {
        var cookie = respuesta.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("__Host-mpv_sesion=", StringComparison.Ordinal));
        var valor = cookie["__Host-mpv_sesion=".Length..];
        return valor[..valor.IndexOf(';', StringComparison.Ordinal)];
    }

    /// <summary>Publicador de trabajos que solo anota los mensajes publicados.</summary>
    public sealed class PublicadorGrabador : IPublicadorDeEnvios
    {
        private readonly List<(Guid MensajeId, Guid? InstitucionId)> _publicados = [];

        public void Publicar(Guid mensajeId, Guid? institucionId)
        {
            lock (_publicados)
            {
                _publicados.Add((mensajeId, institucionId));
            }
        }

        public IReadOnlyList<(Guid MensajeId, Guid? InstitucionId)> Tomar()
        {
            lock (_publicados)
            {
                var copia = _publicados.ToList();
                _publicados.Clear();
                return copia;
            }
        }
    }
}
