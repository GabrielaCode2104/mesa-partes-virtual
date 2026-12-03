using System.Text.Json;

namespace MesaPartes.Api.Middleware;

/// <summary>Escribe errores en formato RFC 9457 (<c>application/problem+json</c>) con el campo <c>codigo</c> (RNF-12).</summary>
internal static class RespuestaProblema
{
    public static async Task EscribirAsync(HttpResponse respuesta, int estado, string codigo, string titulo)
    {
        respuesta.StatusCode = estado;
        respuesta.ContentType = "application/problem+json";
        await JsonSerializer.SerializeAsync(
            respuesta.Body,
            new Dictionary<string, object> { ["type"] = "about:blank", ["title"] = titulo, ["status"] = estado, ["codigo"] = codigo },
            cancellationToken: respuesta.HttpContext.RequestAborted);
    }
}

/// <summary>
/// Protección contra CSRF (T061, R-03, FR-045): complementa a <c>SameSite=Strict</c>. Toda solicitud que modifica datos debe
/// llevar <c>X-Requested-With: mpv</c> (un formulario de otro sitio no puede agregarlo), y si trae <c>Sec-Fetch-Site</c> debe
/// ser <c>same-origin</c> y si trae <c>Origin</c> debe coincidir con el anfitrión de la solicitud. Vale con y sin sesión.
/// </summary>
public sealed class ProteccionCsrfMiddleware(RequestDelegate siguiente)
{
    public const string EncabezadoRequerido = "X-Requested-With";

    public const string ValorRequerido = "mpv";

    private static readonly HashSet<string> MetodosSeguros =
        new(["GET", "HEAD", "OPTIONS", "TRACE"], StringComparer.OrdinalIgnoreCase);

    public async Task InvokeAsync(HttpContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);

        // T273: solo el webhook de Mercado Pago (llamado por el proveedor, no por un navegador, y autenticado por su firma) lleva
        // ExentoDeCsrf; una prueba de arquitectura impide ponerlo en otro endpoint.
        var exento = contexto.GetEndpoint()?.Metadata.GetMetadata<ExentoDeCsrfAttribute>() is not null;
        if (!exento && !MetodosSeguros.Contains(contexto.Request.Method) && !EsLegitima(contexto.Request))
        {
            await RespuestaProblema.EscribirAsync(contexto.Response, StatusCodes.Status403Forbidden, "prohibido", "Solicitud no permitida.");
            return;
        }

        await siguiente(contexto);
    }

    private static bool EsLegitima(HttpRequest solicitud)
    {
        if (!string.Equals(solicitud.Headers[EncabezadoRequerido].ToString(), ValorRequerido, StringComparison.Ordinal))
        {
            return false;
        }

        var sitio = solicitud.Headers["Sec-Fetch-Site"].ToString();
        if (sitio.Length > 0 && !string.Equals(sitio, "same-origin", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var origen = solicitud.Headers.Origin.ToString();
        return origen.Length == 0 || CoincideConElAnfitrion(origen, solicitud);
    }

    private static bool CoincideConElAnfitrion(string origen, HttpRequest solicitud)
    {
        if (!Uri.TryCreate(origen, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return false;
        }

        // Detrás del Worker de Cloudflare el anfitrión original viaja en X-Forwarded-Host (R-01).
        var reenviado = solicitud.Headers["X-Forwarded-Host"].ToString();
        var esperado = reenviado.Length > 0 ? new HostString(reenviado) : solicitud.Host;
        var puertoDelOrigen = uri.IsDefaultPort ? null : (int?)uri.Port;
        var puertoEsperado = esperado.Port is { } p && p != 80 && p != 443 ? p : (int?)null;
        return string.Equals(uri.Host, esperado.Host, StringComparison.OrdinalIgnoreCase) && puertoDelOrigen == puertoEsperado;
    }
}

/// <summary>
/// Exime una acción de la protección CSRF (T273). Solo para el webhook de Mercado Pago: lo llama el proveedor sin sesión ni
/// <c>X-Requested-With</c> y se autentica por la firma <c>x-signature</c>. No usar en ningún endpoint con sesión.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class ExentoDeCsrfAttribute : Attribute;
