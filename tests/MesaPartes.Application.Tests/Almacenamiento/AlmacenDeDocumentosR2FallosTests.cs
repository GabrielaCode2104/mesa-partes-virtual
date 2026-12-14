using System.Net;
using System.Text;
using Amazon.Runtime;
using Amazon.S3;
using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Almacenamiento;
using Microsoft.Extensions.Logging;

namespace MesaPartes.Application.Tests.Almacenamiento;

/// <summary>
/// El adaptador de R2 de los adjuntos convierte un fallo del servicio de almacenamiento en
/// <see cref="AlmacenamientoNoDisponibleException"/> y registra solo el estado, el código del error y el bucket: nunca claves,
/// URL firmadas, el mensaje del servicio ni el cuerpo de la solicitud.
/// </summary>
public sealed class AlmacenDeDocumentosR2FallosTests
{
    private const string Bucket = "mpv-documentos";
    private const string Clave = "instituciones/11111111-1111-1111-1111-111111111111/borradores/22222222-2222-2222-2222-222222222222/33333333-3333-3333-3333-333333333333";

    [Fact]
    public async Task Guardar_con_acceso_denegado_lanza_almacenamiento_no_disponible_y_registra_solo_estado_codigo_y_bucket()
    {
        var registros = new Registros();
        using var cliente = Crear(HttpStatusCode.Forbidden, "AccessDenied", "mensaje-secreto-del-servicio");
        var almacen = new AlmacenDeDocumentosR2(cliente, Bucket, registros);

        var error = await Assert.ThrowsAsync<AlmacenamientoNoDisponibleException>(
            () => almacen.GuardarAsync(Clave, [1, 2, 3], TestContext.Current.CancellationToken));

        Assert.DoesNotContain("mensaje-secreto-del-servicio", error.Message, StringComparison.Ordinal);
        var texto = registros.Texto;
        Assert.Contains("403", texto, StringComparison.Ordinal);
        Assert.Contains("AccessDenied", texto, StringComparison.Ordinal);
        Assert.Contains(Bucket, texto, StringComparison.Ordinal);
        Assert.DoesNotContain("mensaje-secreto-del-servicio", texto, StringComparison.Ordinal);
        Assert.DoesNotContain(Clave, texto, StringComparison.Ordinal);
        Assert.DoesNotContain("clave-de-prueba", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("AmazonS3Exception", texto, StringComparison.Ordinal); // sin traza ni excepción adjunta
    }

    [Fact]
    public async Task Leer_con_error_del_servicio_lanza_almacenamiento_no_disponible_pero_un_objeto_inexistente_sigue_siendo_nulo()
    {
        using var caido = Crear(HttpStatusCode.InternalServerError, "InternalError", "x");
        await Assert.ThrowsAsync<AlmacenamientoNoDisponibleException>(
            () => new AlmacenDeDocumentosR2(caido, Bucket, new Registros()).LeerAsync(Clave, TestContext.Current.CancellationToken));

        using var ausente = Crear(HttpStatusCode.NotFound, "NoSuchKey", "x");
        Assert.Null(await new AlmacenDeDocumentosR2(ausente, Bucket, new Registros()).LeerAsync(Clave, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Eliminar_con_error_del_servicio_lanza_almacenamiento_no_disponible()
    {
        using var cliente = Crear(HttpStatusCode.ServiceUnavailable, "ServiceUnavailable", "x");
        await Assert.ThrowsAsync<AlmacenamientoNoDisponibleException>(
            () => new AlmacenDeDocumentosR2(cliente, Bucket, new Registros()).EliminarAsync(Clave, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Guardar_no_firma_el_contenido_por_bloques_como_el_adaptador_de_logotipos()
    {
        // T483 (R-233): R2 no admite el encuadre aws-chunked de STREAMING-AWS4-HMAC-SHA256-PAYLOAD.
        var servidor = new Captura();
        using var cliente = AlmacenDeLogotipos.CrearClienteS3(
            "https://cuenta.r2.test", "clave-de-prueba", "secreto-de-prueba-que-no-es-real", new Fabrica(servidor));

        await new AlmacenDeDocumentosR2(cliente, Bucket).GuardarAsync(Clave, [1, 2, 3, 4], TestContext.Current.CancellationToken);

        Assert.NotEqual("STREAMING-AWS4-HMAC-SHA256-PAYLOAD", servidor.Sha256);
        Assert.DoesNotContain("aws-chunked", servidor.ContentEncoding, StringComparison.Ordinal);
    }

    private sealed class Captura : HttpMessageHandler
    {
        public string Sha256 { get; private set; } = string.Empty;

        public string ContentEncoding { get; private set; } = string.Empty;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sha256 = request.Headers.TryGetValues("X-Amz-Content-SHA256", out var v) ? v.First() : string.Empty;
            ContentEncoding = string.Join(',', request.Content?.Headers.ContentEncoding ?? []);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private static AmazonS3Client Crear(HttpStatusCode estado, string codigo, string mensaje)
        => AlmacenDeLogotipos.CrearClienteS3(
            "https://cuenta.r2.test", "clave-de-prueba", "secreto-de-prueba-que-no-es-real", new Fabrica(new Servidor(estado, codigo, mensaje)));

    private sealed class Fabrica(HttpMessageHandler servidor) : HttpClientFactory
    {
        public override HttpClient CreateHttpClient(IClientConfig clientConfig) => new(servidor);
    }

    private sealed class Servidor(HttpStatusCode estado, string codigo, string mensaje) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(estado)
            {
                Content = new StringContent(
                    $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><Error><Code>{codigo}</Code><Message>{mensaje}</Message></Error>",
                    Encoding.UTF8, "application/xml"),
            });
    }

    private sealed class Registros : ILogger<AlmacenDeDocumentosR2>
    {
        private readonly List<string> _lineas = [];

        public string Texto => string.Join('\n', _lineas);

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => _lineas.Add(formatter(state, exception) + (exception is null ? string.Empty : " " + exception));
    }
}
