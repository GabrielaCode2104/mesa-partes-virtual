using System.Security.Claims;
using System.Text.Encodings.Web;
using MesaPartes.Api.Middleware;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Domain.Seguridad;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace MesaPartes.Api.Configuracion;

/// <summary>Cookie de sesión de R-03: <c>__Host-mpv_sesion</c>, <c>HttpOnly</c>, <c>Secure</c>, <c>SameSite=Strict</c>, <c>Path=/</c> y sin <c>Domain</c>.</summary>
public static class CookieDeSesion
{
    /// <summary>El prefijo <c>__Host-</c> obliga al navegador a exigir <c>Secure</c>, <c>Path=/</c> y ningún <c>Domain</c>.</summary>
    public const string Nombre = "__Host-mpv_sesion";

    public static void Escribir(HttpResponse respuesta, string valor, DateTimeOffset expiraAbsoluta)
    {
        ArgumentNullException.ThrowIfNull(respuesta);
        respuesta.Cookies.Append(Nombre, valor, Opciones(expiraAbsoluta));
    }

    /// <summary>
    /// Vuelve a emitir la cookie de la solicitud con el vencimiento actual de su sesión. La cookie de una sesión pendiente vive
    /// solo <c>DuracionDeSesionPendiente</c>; al completar el segundo factor la sesión pasa a activa en el servidor, y sin esta
    /// reemisión el navegador descartaría la cookie a los pocos minutos y la siguiente solicitud llegaría sin sesión.
    /// El valor no cambia (el secreto solo existe en la cookie): solo se actualiza su vencimiento.
    /// </summary>
    public static async Task RenovarVencimientoAsync(HttpContext contexto, ISesiones sesiones, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(sesiones);

        if (!contexto.Request.Cookies.TryGetValue(Nombre, out var valor))
        {
            return;
        }

        var resultado = await sesiones.ValidarAsync(valor, cancelacion);
        if (!resultado.EsFallo)
        {
            Escribir(contexto.Response, valor, resultado.Valor.ExpiraAbsoluta);
        }
    }

    public static void Borrar(HttpResponse respuesta)
    {
        ArgumentNullException.ThrowIfNull(respuesta);
        respuesta.Cookies.Delete(Nombre, Opciones(null));
    }

    private static CookieOptions Opciones(DateTimeOffset? expira) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        Expires = expira,
        IsEssential = true,
    };
}

/// <summary>Nombres de las políticas de autorización (FR-025, R-03).</summary>
public static partial class Politicas
{
    /// <summary>Sesión activa; es la política por defecto de <c>[Authorize]</c>.</summary>
    public const string SesionActiva = "sesion_activa";

    /// <summary>Solo para completar el segundo factor.</summary>
    public const string PendienteSegundoFactor = "pendiente_segundo_factor";

    /// <summary>Solo para configurar el segundo factor (personal y superadministradores sin él, FR-022, FR-043).</summary>
    public const string PendienteConfigurar = "pendiente_configurar";

    /// <summary>Cualquier sesión válida, en cualquier estado (consultar o cerrar la sesión).</summary>
    public const string CualquierSesion = "cualquier_sesion";

    /// <summary>Sesión activa o pendiente de configurar el segundo factor (configurarlo desde la cuenta).</summary>
    public const string ActivaOPendienteConfigurar = "activa_o_pendiente_configurar";
}

/// <summary>Registro de la autenticación por sesión de servidor y de sus políticas.</summary>
public static class AutenticacionConfiguracion
{
    public const string Esquema = "Sesion";

    public const string TipoDeEstado = "estado_sesion";

    public const string TipoDeSesion = "sesion_id";

    public const string TipoDeInstitucion = "institucion_id";

    public const string TipoDeExpiracion = "expira_inactividad";

    public static IServiceCollection AgregarAutenticacionPorSesion(this IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        servicios.AddAuthentication(Esquema)
            .AddScheme<AuthenticationSchemeOptions, ManejadorDeSesion>(Esquema, null);
        servicios.AddAuthorizationBuilder()
            .SetDefaultPolicy(PoliticaDeEstado(EstadosDeSesion.Activa))
            .AddPolicy(Politicas.SesionActiva, PoliticaDeEstado(EstadosDeSesion.Activa))
            .AddPolicy(Politicas.PendienteSegundoFactor, PoliticaDeEstado(EstadosDeSesion.PendienteSegundoFactor))
            .AddPolicy(Politicas.PendienteConfigurar, PoliticaDeEstado(EstadosDeSesion.PendienteConfigurar))
            .AddPolicy(
                Politicas.CualquierSesion,
                new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder(Esquema).RequireAuthenticatedUser().Build())
            .AddPolicy(
                Politicas.ActivaOPendienteConfigurar,
                new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder(Esquema)
                    .RequireAuthenticatedUser()
                    .RequireClaim(TipoDeEstado, EstadosDeSesion.Activa, EstadosDeSesion.PendienteConfigurar)
                    .Build());
        return servicios;
    }

    /// <summary>Protección contra CSRF; va después de la autenticación y antes de la autorización.</summary>
    public static IApplicationBuilder UsarProteccionCsrf(this IApplicationBuilder aplicacion)
    {
        ArgumentNullException.ThrowIfNull(aplicacion);
        return aplicacion.UseMiddleware<ProteccionCsrfMiddleware>();
    }

    private static Microsoft.AspNetCore.Authorization.AuthorizationPolicy PoliticaDeEstado(string estado)
        => new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder(Esquema)
            .RequireAuthenticatedUser()
            .RequireClaim(TipoDeEstado, estado)
            .Build();
}

/// <summary>
/// Autenticación por cookie de sesión opaca: valida la cookie con <see cref="ISesiones"/> contra la institución de la
/// solicitud y arma el usuario con su rol y el estado de la sesión. Responde 401 y 403 en formato RFC 9457.
/// </summary>
public sealed class ManejadorDeSesion(
    IOptionsMonitor<AuthenticationSchemeOptions> opciones, ILoggerFactory registro, UrlEncoder codificador, ISesiones sesiones)
    : AuthenticationHandler<AuthenticationSchemeOptions>(opciones, registro, codificador)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Cookies.TryGetValue(CookieDeSesion.Nombre, out var cookie))
        {
            return AuthenticateResult.NoResult();
        }

        var resultado = await sesiones.ValidarAsync(cookie, Context.RequestAborted);
        if (resultado.EsFallo)
        {
            return AuthenticateResult.Fail("sesion_no_valida");
        }

        var sesion = resultado.Valor;
        var identidad = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, sesion.UsuarioId.ToString("D")),
            new Claim(ClaimTypes.NameIdentifier, sesion.UsuarioId.ToString("D")),
            new Claim(ClaimTypes.Role, sesion.Rol),
            new Claim(AutenticacionConfiguracion.TipoDeEstado, sesion.Estado),
            new Claim(AutenticacionConfiguracion.TipoDeSesion, sesion.Id.ToString("D")),
            new Claim(AutenticacionConfiguracion.TipoDeInstitucion, sesion.InstitucionId?.ToString("D") ?? string.Empty),
            new Claim(
                AutenticacionConfiguracion.TipoDeExpiracion,
                sesion.ExpiraInactividad.ToString("O", System.Globalization.CultureInfo.InvariantCulture)),
        ],
        Scheme.Name, ClaimTypes.Name, ClaimTypes.Role);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identidad), Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
        => RespuestaProblema.EscribirAsync(Response, StatusCodes.Status401Unauthorized, "no_autenticado", "Debe iniciar sesión.");

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
        => RespuestaProblema.EscribirAsync(Response, StatusCodes.Status403Forbidden, "prohibido", "No tiene permiso para esta acción.");
}
