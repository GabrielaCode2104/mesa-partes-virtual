using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using MesaPartes.Application.Puertos;
using Microsoft.AspNetCore.RateLimiting;

namespace MesaPartes.Api.Configuracion;

/// <summary>Límites de solicitudes por política (R-11); valores en la sección <c>Limites</c> de la configuración.</summary>
public sealed class LimitesOptions
{
    /// <summary>Inicio de sesión por IP e institución.</summary>
    public int InicioDeSesionPorMinuto { get; set; } = 10;

    /// <summary>Registro y activación de invitaciones por IP e institución.</summary>
    public int RegistroPorMinuto { get; set; } = 5;

    /// <summary>Recuperación de contraseña por IP e institución.</summary>
    public int RecuperacionPorMinuto { get; set; } = 5;

    /// <summary>Solicitud de códigos por IP e institución (el límite por destino vive en la base de datos, T055).</summary>
    public int CodigosPorMinuto { get; set; } = 10;

    /// <summary>Búsquedas de administrados por DNI del administrador de la institución (T125, FR-023), por IP e institución.</summary>
    public int BusquedaDeAdministradosPorMinuto { get; set; } = 10;

    /// <summary>
    /// Notificaciones de Mercado Pago por IP e institución (T273, FR-219). Holgado: el proveedor reintenta y agrupa avisos, y un
    /// rechazo de más solo hace que reintente; limita ráfagas de mensajes falsos que obligarían a validar firmas sin parar.
    /// </summary>
    public int NotificacionesDePagoPorMinuto { get; set; } = 120;
}

/// <summary>Nombres de las políticas de limitación.</summary>
public static class PoliticasDeLimite
{
    public const string InicioDeSesion = "limite_inicio_sesion";
    public const string Registro = "limite_registro";
    public const string Recuperacion = "limite_recuperacion";
    public const string Codigos = "limite_codigos";
    public const string BusquedaDeAdministrados = "limite_busqueda_administrados";
    public const string NotificacionesDePago = "limite_notificaciones_pago";
    public const string ReconsultaDePago = "limite_reconsulta_pago";
}

/// <summary>
/// Limitación de solicitudes (T066, R-11): limitador nativo de ASP.NET Core por IP e institución como defensa en profundidad
/// contra ráfagas. Los límites críticos para la seguridad no dependen de él: el bloqueo de cuenta y los códigos de
/// verificación se cuentan en PostgreSQL (T055, T063) porque la memoria de cada réplica no vale para todas. Responde
/// <c>429</c> con <c>Retry-After</c> y el código <c>demasiadas_solicitudes</c>.
/// </summary>
public static class LimitacionConfiguracion
{
    public static IServiceCollection AgregarLimitacion(this IServiceCollection servicios, LimitesOptions limites)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(limites);

        servicios.AddRateLimiter(opciones =>
        {
            opciones.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            opciones.AddPolicy(PoliticasDeLimite.InicioDeSesion, contexto => Ventana(contexto, "inicio", limites.InicioDeSesionPorMinuto));
            opciones.AddPolicy(PoliticasDeLimite.Registro, contexto => Ventana(contexto, "registro", limites.RegistroPorMinuto));
            opciones.AddPolicy(PoliticasDeLimite.Recuperacion, contexto => Ventana(contexto, "recuperacion", limites.RecuperacionPorMinuto));
            opciones.AddPolicy(PoliticasDeLimite.Codigos, contexto => Ventana(contexto, "codigos", limites.CodigosPorMinuto));
            opciones.AddPolicy(
                PoliticasDeLimite.BusquedaDeAdministrados, contexto => Ventana(contexto, "busqueda_administrados", limites.BusquedaDeAdministradosPorMinuto));
            opciones.AddPolicy(
                PoliticasDeLimite.NotificacionesDePago, contexto => Ventana(contexto, "notificaciones_pago", limites.NotificacionesDePagoPorMinuto));
            opciones.AddPolicy(PoliticasDeLimite.ReconsultaDePago, ReconsultaDePago);
            opciones.OnRejected = async (contexto, cancelacion) =>
            {
                if (contexto.Lease.TryGetMetadata(MetadataName.RetryAfter, out var espera))
                {
                    contexto.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(espera.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                }
                else
                {
                    contexto.HttpContext.Response.Headers.RetryAfter = "60";
                }

                await Middleware.RespuestaProblema.EscribirAsync(
                    contexto.HttpContext.Response, StatusCodes.Status429TooManyRequests, "demasiadas_solicitudes",
                    "Hizo demasiadas solicitudes. Espere un momento.");
            };
        });
        return servicios;
    }

    /// <summary>
    /// «Actualizar estado» del pago (T508, FR-321): una consulta cada 5 segundos por persona y expediente. La ventana es fija y no se
    /// configura, porque es la regla del contrato y no un ajuste operativo. Cada consulta cuesta una llamada a Mercado Pago.
    /// </summary>
    private static RateLimitPartition<string> ReconsultaDePago(HttpContext contexto)
    {
        var persona = contexto.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? contexto.Connection.RemoteIpAddress?.ToString() ?? "sin-ip";
        return RateLimitPartition.GetFixedWindowLimiter(
            $"{PoliticasDeLimite.ReconsultaDePago}|{persona}|{contexto.Request.Path}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 1,
                Window = TimeSpan.FromSeconds(5),
                QueueLimit = 0,
                AutoReplenishment = true,
            });
    }

    /// <summary>La partición es la IP de origen y la institución de la solicitud: una institución no agota el cupo de otra.</summary>
    private static RateLimitPartition<string> Ventana(HttpContext contexto, string politica, int permitidas)
    {
        var institucion = contexto.RequestServices.GetService<IContextoDeInstitucion>() is { EstaFijado: true, EsPlataforma: false } fijado
            ? fijado.InstitucionId.ToString("N")
            : "plataforma";
        var ip = contexto.Connection.RemoteIpAddress?.ToString() ?? "sin-ip";
        return RateLimitPartition.GetFixedWindowLimiter(
            $"{politica}|{institucion}|{ip}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitidas,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true,
            });
    }
}
