using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MesaPartes.Application.Instituciones;
using MesaPartes.Application.Puertos;
using MesaPartes.ServiceDefaults;
using Microsoft.Extensions.Options;

namespace MesaPartes.Api.Middleware;

/// <summary>Configuración de la resolución de institución (sección <c>Plataforma</c> y secreto del Worker).</summary>
public sealed class OpcionesDeResolucion
{
    /// <summary>Dominio de la plataforma, por ejemplo <c>mesadepartesvirtual.win</c>.</summary>
    public string DominioBase { get; set; } = string.Empty;

    /// <summary>
    /// Secreto compartido con el Worker de Cloudflare (T044: User Secrets <c>Worker:SecretoOrigen</c>; en producción,
    /// Key Vault). Nunca en el código ni en el repositorio.
    /// </summary>
    public string SecretoDeOrigen { get; set; } = string.Empty;
}

/// <summary>
/// Primer middleware de la canalización, antes de la autenticación (R-01, R-02, FR-004, FR-005). Exige el secreto de
/// origen del Worker (comparación de tiempo constante), lee <c>X-Forwarded-Host</c>, rechaza anfitriones ajenos al dominio
/// y fija el contexto: plataforma (<c>admin</c>) o institución. Responde <c>404 institucion_no_encontrada</c> ante un
/// subdominio desconocido o que no puede ser una institución y <c>403 institucion_no_disponible</c> ante una institución
/// desactivada, sin dejar ningún contexto fijado (salvo en las acciones con <see cref="DisponibleConInstitucionDesactivadaAttribute"/>,
/// que la resuelven igual). Los errores usan el formato RFC 9457 con el campo <c>codigo</c>.
/// </summary>
public sealed class ResolucionDeInstitucionMiddleware
{
    /// <summary>Encabezado con el anfitrión original; lo fija el Worker, nunca el cliente.</summary>
    public const string EncabezadoDelAnfitrion = "X-Forwarded-Host";

    /// <summary>Encabezado con el secreto de origen que agrega el Worker (T084 debe usar este nombre).</summary>
    public const string EncabezadoDelSecreto = "X-Origin-Secret";

    /// <summary>
    /// IP del visitante que fija el Worker (T453, enmienda 24). No se usa <c>CF-Connecting-IP</c> porque Cloudflare lo
    /// sobrescribe con la IP del Worker en las subsolicitudes hacia otra zona de Cloudflare, como la de Render (R-227).
    /// </summary>
    public const string EncabezadoDeLaIp = "X-Visitor-IP";

    private static readonly string[] RutasExentas = ["/health", "/alive"];

    private readonly RequestDelegate _siguiente;
    private readonly AnalizadorDeAnfitrion _analizador;
    private readonly byte[] _huellaDelSecreto;

    public ResolucionDeInstitucionMiddleware(
        RequestDelegate siguiente, AnalizadorDeAnfitrion analizador, IOptions<OpcionesDeResolucion> opciones)
    {
        ArgumentNullException.ThrowIfNull(siguiente);
        ArgumentNullException.ThrowIfNull(analizador);
        ArgumentNullException.ThrowIfNull(opciones);

        // Falla al construir la canalización, no en la primera solicitud: sin secreto no hay origen que validar.
        if (string.IsNullOrWhiteSpace(opciones.Value.SecretoDeOrigen))
        {
            throw new InvalidOperationException(
                "No está configurado el secreto de origen del Worker (Worker:SecretoOrigen); la API no puede arrancar sin él.");
        }

        _siguiente = siguiente;
        _analizador = analizador;
        _huellaDelSecreto = Huella(opciones.Value.SecretoDeOrigen);
    }

    public async Task InvokeAsync(
        HttpContext contexto, ContextoDeInstitucion institucion, IResolutorDeInstitucion resolutor)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(institucion);
        ArgumentNullException.ThrowIfNull(resolutor);

        // Los sondeos de salud del orquestador no pasan por el Worker y no llevan datos.
        if (RutasExentas.Contains(contexto.Request.Path.Value, StringComparer.OrdinalIgnoreCase))
        {
            await _siguiente(contexto);
            return;
        }

        if (!SecretoValido(contexto))
        {
            await Responder(contexto, StatusCodes.Status403Forbidden, "origen_no_autorizado", "Origen no autorizado.");
            return;
        }

        // R-01, condición 3 (T453): con el secreto válido, la IP la dice el Worker; detrás de Render la de la conexión es la del
        // proxy y todos los visitantes compartirían la limitación y la auditoría. Sin una IP bien formada se conserva la otra.
        if (IpDelVisitante(contexto.Request.Headers[EncabezadoDeLaIp].ToString()) is { } ip)
        {
            contexto.Connection.RemoteIpAddress = ip;
        }

        var anfitrion = _analizador.Analizar(contexto.Request.Headers[EncabezadoDelAnfitrion].ToString());
        if (anfitrion.EsFallo)
        {
            await Responder(contexto, StatusCodes.Status400BadRequest, anfitrion.Error!.Codigo, anfitrion.Error.Mensaje);
            return;
        }

        switch (anfitrion.Valor.Tipo)
        {
            case TipoDeAnfitrion.Plataforma:
                institucion.FijarPlataforma();
                break;

            case TipoDeAnfitrion.Institucion:
                var resuelta = await resolutor.ResolverAsync(anfitrion.Valor.Subdominio!, contexto.RequestAborted);
                if (resuelta is null)
                {
                    await NoEncontrada(contexto);
                    return;
                }

                // FR-261: el webhook de pagos ya iniciados se sigue validando y procesando con la institución desactivada.
                if (!resuelta.EstaActiva
                    && contexto.GetEndpoint()?.Metadata.GetMetadata<DisponibleConInstitucionDesactivadaAttribute>() is null)
                {
                    await Responder(
                        contexto, StatusCodes.Status403Forbidden, "institucion_no_disponible", "La institución no está disponible.");
                    return;
                }

                institucion.FijarInstitucion(resuelta.InstitucionId);
                // T068: la traza de la solicitud lleva la institución solo por su identificador.
                AtributosDeObservabilidad.EtiquetarInstitucion(resuelta.InstitucionId);
                break;

            default:
                await NoEncontrada(contexto);
                return;
        }

        await _siguiente(contexto);
    }

    private static Task NoEncontrada(HttpContext contexto)
        => Responder(contexto, StatusCodes.Status404NotFound, "institucion_no_encontrada", "Institución no encontrada.");

    private bool SecretoValido(HttpContext contexto)
    {
        var recibido = contexto.Request.Headers[EncabezadoDelSecreto].ToString();
        // Se comparan huellas de igual largo en tiempo constante para no revelar el largo ni el contenido del secreto.
        return CryptographicOperations.FixedTimeEquals(Huella(recibido), _huellaDelSecreto);
    }

    private static byte[] Huella(string valor) => SHA256.HashData(Encoding.UTF8.GetBytes(valor));

    /// <summary>
    /// Una sola dirección IPv4 en cuatro octetos o una IPv6, sin puerto, corchetes ni listas; cualquier otra cosa es
    /// <c>null</c>. <see cref="IPAddress.TryParse(string, out IPAddress)"/> sola acepta formas que no son una IP del visitante
    /// (por ejemplo <c>[::1]:80</c> o <c>1</c>).
    /// </summary>
    private static IPAddress? IpDelVisitante(string texto)
    {
        var limpio = texto.Trim();
        if (limpio.Length == 0 || limpio.IndexOfAny([',', '[', ']', ' ', '/']) >= 0
            || !IPAddress.TryParse(limpio, out var ip))
        {
            return null;
        }

        return ip.AddressFamily switch
        {
            AddressFamily.InterNetwork when limpio.Count(c => c == '.') == 3 => ip,
            AddressFamily.InterNetworkV6 when limpio.Contains(':', StringComparison.Ordinal) => ip,
            _ => null,
        };
    }

    private static async Task Responder(HttpContext contexto, int estado, string codigo, string titulo)
    {
        contexto.Response.StatusCode = estado;
        contexto.Response.ContentType = "application/problem+json";
        await JsonSerializer.SerializeAsync(
            contexto.Response.Body,
            new Dictionary<string, object> { ["type"] = "about:blank", ["title"] = titulo, ["status"] = estado, ["codigo"] = codigo },
            cancellationToken: contexto.RequestAborted);
    }
}

/// <summary>Registro de la resolución de institución en el contenedor y en la canalización.</summary>
public static class ResolucionDeInstitucionExtensiones
{
    /// <summary>
    /// Registra las opciones (<c>Plataforma:DominioBase</c> y <c>Worker:SecretoOrigen</c>), el analizador de anfitrión y el
    /// contexto de institución con ámbito de solicitud. El <see cref="IResolutorDeInstitucion"/> lo registra Infrastructure.
    /// </summary>
    public static IServiceCollection AgregarResolucionDeInstitucion(
        this IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        servicios.Configure<OpcionesDeResolucion>(o =>
        {
            o.DominioBase = configuracion["Plataforma:DominioBase"] ?? string.Empty;
            o.SecretoDeOrigen = configuracion["Worker:SecretoOrigen"] ?? string.Empty;
        });
        servicios.AddSingleton(proveedor =>
            new AnalizadorDeAnfitrion(proveedor.GetRequiredService<IOptions<OpcionesDeResolucion>>().Value.DominioBase));
        servicios.AddScoped<ContextoDeInstitucion>();
        servicios.AddScoped<IContextoDeInstitucion>(proveedor => proveedor.GetRequiredService<ContextoDeInstitucion>());
        return servicios;
    }

    /// <summary>Agrega el middleware; debe ir primero en la canalización, antes de la autenticación.</summary>
    public static IApplicationBuilder UsarResolucionDeInstitucion(this IApplicationBuilder aplicacion)
    {
        ArgumentNullException.ThrowIfNull(aplicacion);
        return aplicacion.UseMiddleware<ResolucionDeInstitucionMiddleware>();
    }
}

/// <summary>
/// Deja pasar una acción aunque la institución del <c>Host</c> esté desactivada (T262, FR-261). Solo para el webhook de Mercado
/// Pago: los pagos ya iniciados se siguen validando, procesando y registrando. El resto de la API responde
/// <c>403 institucion_no_disponible</c>; una prueba exige que ningún otro endpoint lo lleve.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class DisponibleConInstitucionDesactivadaAttribute : Attribute;
