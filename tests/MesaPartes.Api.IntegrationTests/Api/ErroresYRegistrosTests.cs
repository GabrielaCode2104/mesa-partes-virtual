using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Aislamiento;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Cuenta;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Cifrado;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MesaPartes.ServiceDefaults;
using OpenTelemetry;
using OpenTelemetry.Logs;

namespace MesaPartes.Api.IntegrationTests.Api;

/// <summary>
/// T066 (RNF-12, R-11, R-20, FR-035) con la API real arrancada con <c>WebApplicationFactory</c> y PostgreSQL real: arranque
/// que resuelve los servicios cableados y falla si falta la clave maestra, resolución de institución por subdominio, errores
/// RFC 9457 con <c>codigo</c>, validación sin eco de los valores, limitación con 429 y <c>Retry-After</c> y redacción de datos
/// personales y credenciales en registros.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class ErroresYRegistrosTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Secreto = "secreto-de-origen-de-prueba-que-no-es-real";
    private const string Dominio = "mesadepartesvirtual.win";

    private readonly string _nombreBase = "t066_" + Guid.NewGuid().ToString("N")[..16];
    private readonly Guid _institucion = Guid.CreateVersion7();
    private readonly string _claveMaestra = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    private readonly string _claveDeHuella = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public async ValueTask InitializeAsync()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        await EsquemaInicial.PrepararAsync(postgres, _nombreBase, cancelacion);
        await postgres.EjecutarEnBaseAsync(
            _nombreBase,
            $"""
            INSERT INTO instituciones (id, nombre, tipo, subdominio, estado, color_institucional, creada_en, actualizada_en)
            VALUES ('{_institucion}', 'Institución de errores', 'publica', 'errores', 'activa', '#1F3A5F', now(), now()),
                   ('{Guid.CreateVersion7()}', 'Institución cerrada', 'publica', 'cerrada', 'desactivada', '#1F3A5F', now(), now());
            """,
            cancelacion);
    }

    public async ValueTask DisposeAsync() => await postgres.EliminarBaseAsync(_nombreBase);

    // ---------- arranque ----------

    [Fact]
    public async Task El_arranque_resuelve_los_servicios_cableados_de_cifrado_sesiones_identidad_y_mensajeria()
    {
        await using var fabrica = Crear();
        await using var ambito = fabrica.Services.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<ContextoDeInstitucion>().FijarInstitucion(_institucion);

        foreach (var tipo in new[]
                 {
                     typeof(IProtectorDeDatos), typeof(IProveedorDeClaves), typeof(IEnvolturaDeClaveMaestra), typeof(CalculadorDeIndiceCiego),
                     typeof(IResolutorDeInstitucion), typeof(ISesiones), typeof(IAutenticacion), typeof(ISegundoFactorDeCuenta),
                     typeof(ICodigosDeVerificacion), typeof(IBandejaDeSalida), typeof(IRegistroDeAuditoria), typeof(ICacheDeInstitucion),
                     typeof(IConstructorDeEnlaces), typeof(IPublicadorDeEnvios), typeof(Infrastructure.Persistencia.MesaPartesDbContext),
                 })
        {
            Assert.NotNull(ambito.ServiceProvider.GetRequiredService(tipo));
        }

        // La clave de datos de una institución se crea y se recupera con el rol de cifrado, envuelta con la clave maestra.
        var protector = ambito.ServiceProvider.GetRequiredService<IProtectorDeDatos>();
        var sobre = protector.Cifrar("dato de prueba", "usuarios", "dni", Guid.CreateVersion7());
        Assert.NotEmpty(sobre);
    }

    [Theory]
    [InlineData("Cifrado:ClaveMaestraLocal")]
    [InlineData("Auditoria:ClaveHuella")]
    [InlineData("Worker:SecretoOrigen")]
    [InlineData("Plataforma:DominioBase")]
    [InlineData("ConnectionStrings:Cifrado")]
    [InlineData("ConnectionStrings:Aplicacion")]
    public async Task El_arranque_falla_con_el_nombre_de_la_configuracion_que_falta_y_sin_revelar_valores(string faltante)
    {
        await using var fabrica = Crear(omitir: faltante);

        var error = Record.Exception(() => fabrica.CreateClient());

        Assert.NotNull(error);
        var texto = error.ToString();
        Assert.Contains(faltante, texto, StringComparison.Ordinal);
        Assert.DoesNotContain(_claveMaestra, texto, StringComparison.Ordinal);
        Assert.DoesNotContain(Secreto, texto, StringComparison.Ordinal);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Una_clave_maestra_que_no_es_de_256_bits_hace_fallar_el_arranque()
    {
        await using var fabrica = Crear(sustituciones: new() { ["Cifrado:ClaveMaestraLocal"] = Convert.ToBase64String(new byte[16]) });

        var error = Record.Exception(() => fabrica.CreateClient());

        Assert.Contains("Cifrado:ClaveMaestraLocal", error!.ToString(), StringComparison.Ordinal);
        await Task.CompletedTask;
    }

    // ---------- resolución de institución ----------

    [Fact]
    public async Task La_institucion_se_resuelve_por_subdominio_con_la_funcion_de_base_de_datos()
    {
        await using var fabrica = Crear();
        using var cliente = fabrica.CreateClient();

        var desconocida = await Pedir(cliente, HttpMethod.Get, "/no-importa", "noexiste");
        var cerrada = await Pedir(cliente, HttpMethod.Get, "/no-importa", "cerrada");
        var conocida = await Pedir(cliente, HttpMethod.Get, "/ruta-que-no-existe", "errores");

        Assert.Equal(HttpStatusCode.NotFound, desconocida.StatusCode);
        Assert.Equal("institucion_no_encontrada", await CodigoAsync(desconocida));
        Assert.Equal(HttpStatusCode.Forbidden, cerrada.StatusCode);
        Assert.Equal("institucion_no_disponible", await CodigoAsync(cerrada));
        // Una institución activa pasa la resolución y llega al enrutador.
        Assert.Equal(HttpStatusCode.NotFound, conocida.StatusCode);
        Assert.Equal("no_encontrado", await CodigoAsync(conocida));
    }

    [Fact]
    public async Task Sin_el_secreto_de_origen_del_Worker_la_solicitud_se_rechaza()
    {
        await using var fabrica = Crear();
        using var cliente = fabrica.CreateClient();
        using var solicitud = new HttpRequestMessage(HttpMethod.Get, "/x");
        solicitud.Headers.Add("X-Forwarded-Host", $"errores.{Dominio}");

        var respuesta = await cliente.SendAsync(solicitud, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    // ---------- errores y validación ----------

    [Fact]
    public async Task Un_cuerpo_invalido_responde_422_con_codigo_validacion_y_errores_por_campo_sin_el_valor_enviado()
    {
        await using var fabrica = Crear();
        using var cliente = fabrica.CreateClient();

        var respuesta = await Pedir(cliente, HttpMethod.Post, "/auth/iniciar-sesion", "errores", new { dni = "dni-secreto-123", contrasena = "x" });
        var texto = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        using var documento = JsonDocument.Parse(texto);
        Assert.Equal("validacion", documento.RootElement.GetProperty("codigo").GetString());
        Assert.Contains(documento.RootElement.GetProperty("errores").EnumerateArray(), e => e.GetProperty("campo").GetString() == "Dni");
        Assert.DoesNotContain("dni-secreto-123", texto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Un_json_mal_formado_tambien_responde_el_formato_del_contrato()
    {
        await using var fabrica = Crear();
        using var cliente = fabrica.CreateClient();
        using var solicitud = Solicitud(HttpMethod.Post, "/auth/iniciar-sesion", "errores");
        solicitud.Content = new StringContent("{ esto no es json", System.Text.Encoding.UTF8, "application/json");

        var respuesta = await cliente.SendAsync(solicitud, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("validacion", await CodigoAsync(respuesta));
    }

    [Fact]
    public async Task Una_excepcion_no_controlada_responde_500_error_interno_sin_mensaje_ni_traza_y_sin_datos_en_el_registro()
    {
        var registros = new RegistroEnMemoria();
        var middleware = new ManejoDeErroresMiddleware(
            _ => throw new InvalidOperationException("detalle interno con DNI 45678912 y Host=db;Password=secreta"),
            registros.Crear<ManejoDeErroresMiddleware>());
        var contexto = new DefaultHttpContext();
        contexto.Response.Body = new MemoryStream();
        contexto.Request.Method = "POST";

        await middleware.InvokeAsync(contexto);

        Assert.Equal(StatusCodes.Status500InternalServerError, contexto.Response.StatusCode);
        contexto.Response.Body.Position = 0;
        var cuerpo = await new StreamReader(contexto.Response.Body).ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.Contains("error_interno", cuerpo, StringComparison.Ordinal);
        Assert.DoesNotContain("45678912", cuerpo + registros.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Password", cuerpo + registros.Texto, StringComparison.Ordinal);
        Assert.Contains("InvalidOperationException", registros.Texto, StringComparison.Ordinal); // solo el tipo
    }

    [Fact]
    public async Task Un_fallo_del_almacenamiento_responde_503_almacenamiento_no_disponible_con_mensaje_claro_sin_dos_puntos()
    {
        var registros = new RegistroEnMemoria();
        var middleware = new ManejoDeErroresMiddleware(
            _ => throw new AlmacenamientoNoDisponibleException(),
            registros.Crear<ManejoDeErroresMiddleware>());
        var contexto = new DefaultHttpContext();
        contexto.Response.Body = new MemoryStream();
        contexto.Request.Method = "POST";

        await middleware.InvokeAsync(contexto);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, contexto.Response.StatusCode);
        contexto.Response.Body.Position = 0;
        var cuerpo = await new StreamReader(contexto.Response.Body).ReadToEndAsync(TestContext.Current.CancellationToken);
        using var json = JsonDocument.Parse(cuerpo);
        Assert.Equal("almacenamiento_no_disponible", json.RootElement.GetProperty("codigo").GetString());
        var titulo = json.RootElement.GetProperty("title").GetString()!;
        Assert.DoesNotContain(':', titulo);
        Assert.Contains("inténtelo", titulo, StringComparison.OrdinalIgnoreCase);
    }

    // ---------- limitación ----------

    [Fact]
    public async Task Superado_el_limite_de_inicios_de_sesion_responde_429_con_Retry_After_y_el_codigo_del_contrato()
    {
        await using var fabrica = Crear(sustituciones: new() { ["Limites:InicioDeSesionPorMinuto"] = "2" });
        using var cliente = fabrica.CreateClient();
        var cuerpo = new { dni = "45678912", contrasena = "una-contrasena-cualquiera" };

        var primera = await Pedir(cliente, HttpMethod.Post, "/auth/iniciar-sesion", "errores", cuerpo);
        var segunda = await Pedir(cliente, HttpMethod.Post, "/auth/iniciar-sesion", "errores", cuerpo);
        var tercera = await Pedir(cliente, HttpMethod.Post, "/auth/iniciar-sesion", "errores", cuerpo);

        Assert.Equal(HttpStatusCode.Unauthorized, primera.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, segunda.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, tercera.StatusCode);
        Assert.True(tercera.Headers.TryGetValues("Retry-After", out var espera));
        Assert.InRange(int.Parse(espera.Single(), System.Globalization.CultureInfo.InvariantCulture), 1, 60);
        Assert.Equal("demasiadas_solicitudes", await CodigoAsync(tercera));
    }

    [Fact]
    public async Task El_limite_es_por_institucion_una_no_agota_el_cupo_de_otra()
    {
        await using var fabrica = Crear(sustituciones: new() { ["Limites:InicioDeSesionPorMinuto"] = "1" });
        using var cliente = fabrica.CreateClient();
        var cuerpo = new { dni = "45678912", contrasena = "una-contrasena-cualquiera" };

        await Pedir(cliente, HttpMethod.Post, "/auth/iniciar-sesion", "errores", cuerpo);
        var agotada = await Pedir(cliente, HttpMethod.Post, "/auth/iniciar-sesion", "errores", cuerpo);
        var otra = await Pedir(cliente, HttpMethod.Post, "/auth/iniciar-sesion", "cerrada", cuerpo); // desactivada: 403, pero no limitada

        Assert.Equal(HttpStatusCode.TooManyRequests, agotada.StatusCode);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, otra.StatusCode);
    }

    // ---------- redacción ----------

    [Theory]
    [InlineData("DNI 45678912 no válido", "DNI [REDACTADO] no válido")]
    [InlineData("celular 987654321.", "celular [REDACTADO].")]
    [InlineData("correo rosa.quispe@ejemplo.pe enviado", "correo [REDACTADO] enviado")]
    [InlineData("Authorization: Bearer abc.def-123", "Authorization: Bearer [REDACTADO]")]
    [InlineData("llegó Bearer abc.def-123 en el registro", "llegó Bearer [REDACTADO] en el registro")]
    [InlineData("Cookie: __Host-mpv_sesion=aaaa.bbbb; otra=1", "Cookie: [REDACTADO]; otra=1")]
    [InlineData("/invitacion?token=ABCDEF123456", "/invitacion?token=[REDACTADO]")]
    public void La_redaccion_reemplaza_datos_personales_y_credenciales(string original, string esperado)
    {
        Assert.Equal(esperado, Redaccion.Redactar(original));
    }

    [Theory]
    [InlineData("Solicitud completada en 120 ms (estado 200)")]
    [InlineData("Institución 0192a5e0-7b3c-7a11-8f00-1234567890ab")]
    public void La_redaccion_no_toca_mensajes_sin_datos_personales(string texto)
    {
        Assert.Equal(texto, Redaccion.Redactar(texto));
    }

    [Fact]
    public void El_procesador_de_registros_redacta_el_mensaje_antes_de_exportarlo()
    {
        var exportados = new List<string>();
        using var fabrica = LoggerFactory.Create(registro => registro.AddOpenTelemetry(opciones =>
        {
            opciones.IncludeFormattedMessage = true;
            opciones.AddProcessor(new ProcesadorDeRedaccionDeRegistros());
            opciones.AddProcessor(new SimpleLogRecordExportProcessor(new ExportadorEnMemoria(exportados)));
        }));

#pragma warning disable CA1848 // Prueba de un mensaje cualquiera: no necesita un delegado LoggerMessage.
        fabrica.CreateLogger("prueba").LogWarning("Falló el DNI {Dni} del correo {Correo}", "45678912", "rosa@ejemplo.pe");
#pragma warning restore CA1848

        var texto = string.Join('\n', exportados);
        Assert.Contains(Redaccion.Reemplazo, texto, StringComparison.Ordinal);
        Assert.DoesNotContain("45678912", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("rosa@ejemplo.pe", texto, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http.request.header.cookie", true)]
    [InlineData("http.request.header.authorization", true)]
    [InlineData("url.query", true)]
    [InlineData("http.request.method", false)]
    [InlineData("mpv.institucion_id", false)]
    public void Los_atributos_con_credenciales_se_eliminan_de_las_trazas(string clave, bool prohibido)
    {
        Assert.Equal(prohibido, Redaccion.EsAtributoProhibido(clave));
    }

    // ---------- Apoyo ----------

    private WebApplicationFactory<Program> Crear(string? omitir = null, Dictionary<string, string>? sustituciones = null)
    {
        var configuracion = new Dictionary<string, string>
        {
            ["ConnectionStrings:Aplicacion"] = postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Aplicacion),
            ["ConnectionStrings:Cifrado"] = postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Cifrado),
            ["Cifrado:ClaveMaestraLocal"] = _claveMaestra,
            ["Auditoria:ClaveHuella"] = _claveDeHuella,
            ["Worker:SecretoOrigen"] = Secreto,
            ["Plataforma:DominioBase"] = Dominio,
        };
        foreach (var (clave, valor) in sustituciones ?? [])
        {
            configuracion[clave] = valor;
        }

        if (omitir is not null)
        {
            configuracion.Remove(omitir);
        }

        return new WebApplicationFactory<Program>().WithWebHostBuilder(constructor =>
        {
            constructor.UseEnvironment("Development");
            constructor.Aislar();
            foreach (var (clave, valor) in configuracion)
            {
                constructor.UseSetting(clave, valor);
            }

            // Si falta una clave, que el valor no venga de otra fuente (variables de entorno o secretos del equipo).
            if (omitir is not null)
            {
                constructor.UseSetting(omitir, string.Empty);
            }
        });
    }

    private static HttpRequestMessage Solicitud(HttpMethod metodo, string ruta, string subdominio)
    {
        var solicitud = new HttpRequestMessage(metodo, ruta);
        solicitud.Headers.Add("X-Forwarded-Host", $"{subdominio}.{Dominio}");
        solicitud.Headers.Add("X-Origin-Secret", Secreto);
        solicitud.Headers.Add("X-Requested-With", "mpv");
        return solicitud;
    }

    private static async Task<HttpResponseMessage> Pedir(HttpClient cliente, HttpMethod metodo, string ruta, string subdominio, object? cuerpo = null)
    {
        using var solicitud = Solicitud(metodo, ruta, subdominio);
        if (cuerpo is not null)
        {
            solicitud.Content = JsonContent.Create(cuerpo);
        }

        return await cliente.SendAsync(solicitud, TestContext.Current.CancellationToken);
    }

    private static async Task<string?> CodigoAsync(HttpResponseMessage respuesta)
    {
        using var documento = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return documento.RootElement.GetProperty("codigo").GetString();
    }

    private sealed class ExportadorEnMemoria(List<string> destino) : BaseExporter<LogRecord>
    {
        public override ExportResult Export(in Batch<LogRecord> lote)
        {
            foreach (var registro in lote)
            {
                destino.Add(registro.FormattedMessage + " " + string.Join(' ', registro.Attributes?.Select(a => $"{a.Key}={a.Value}") ?? []));
            }

            return ExportResult.Success;
        }
    }

    private sealed class RegistroEnMemoria
    {
        private readonly List<string> _lineas = [];

        public string Texto => string.Join('\n', _lineas);

        public ILogger<T> Crear<T>() => new Capturador<T>(_lineas);

        private sealed class Capturador<T>(List<string> lineas) : ILogger<T>
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => lineas.Add(formatter(state, exception) + (exception is null ? string.Empty : " " + exception));
        }
    }
}
