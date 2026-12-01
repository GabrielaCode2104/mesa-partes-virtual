using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Cuenta;
using MesaPartes.Domain.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MesaPartes.Api.Controladores;

/// <summary>Configuración del segundo factor de la propia cuenta (T063, FR-021 a FR-023).</summary>
[ApiController]
[Route("cuenta")]
public sealed class CuentaController(ISegundoFactorDeCuenta segundoFactor, ISesiones sesiones) : ControllerBase
{
    /// <summary>Datos de la cuenta propia con la identidad y el contacto enmascarados (FR-045).</summary>
    [HttpGet]
    [Authorize(Policy = Politicas.SesionActiva)]
    public async Task<IActionResult> Obtener([FromServices] ICuenta cuenta, CancellationToken cancelacion)
    {
        var resultado = await cuenta.ObtenerAsync(UsuarioId, User.FindFirstValue(ClaimTypes.Role)!, cancelacion);
        if (resultado.EsFallo)
        {
            return RespuestasDeError.De(resultado.Error!);
        }

        var d = resultado.Valor;
        return Ok(new CuentaRespuesta(
            d.DniEnmascarado, d.Nombres, d.CorreoEnmascarado, d.CelularEnmascarado, d.CorreoVerificado, d.CelularVerificado,
            d.ContrasenaCambiadaEn, d.SegundoFactorActivo, d.SegundoFactorObligatorio, d.Roles, d.AreaNombre, d.TieneCasilla));
    }

    /// <summary>Cambia la contraseña con la actual y, si hay segundo factor, un código; cierra las demás sesiones y avisa al correo (FR-045).</summary>
    [HttpPut("contrasena")]
    [Authorize(Policy = Politicas.SesionActiva)]
    [EnableRateLimiting(PoliticasDeLimite.Recuperacion)]
    public async Task<IActionResult> CambiarContrasena(
        [FromBody] CambiarContrasenaSolicitud solicitud, [FromServices] ICuenta cuenta, CancellationToken cancelacion)
    {
        var sesionId = Guid.Parse(User.FindFirstValue(AutenticacionConfiguracion.TipoDeSesion)!);
        var resultado = await cuenta.CambiarContrasenaAsync(
            UsuarioId, sesionId, solicitud.ContrasenaActual, solicitud.ContrasenaNueva, solicitud.CodigoSegundoFactor,
            HttpContext.Connection.RemoteIpAddress?.ToString(), cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : NoContent();
    }

    [HttpPost("segundo-factor")]
    [Authorize(Policy = Politicas.ActivaOPendienteConfigurar)]
    public async Task<IActionResult> IniciarConfiguracion(CancellationToken cancelacion)
    {
        var resultado = await segundoFactor.IniciarConfiguracionAsync(UsuarioId, cancelacion);
        return resultado.EsFallo
            ? RespuestasDeError.De(resultado.Error!)
            : Ok(new { claveManual = resultado.Valor.ClaveManual, uriOtpauth = resultado.Valor.UriOtpauth });
    }

    /// <summary>Desactiva el segundo factor; solo para administrados sin perfil de personal (FR-021, FR-022).</summary>
    [HttpDelete("segundo-factor")]
    [Authorize(Policy = Politicas.SesionActiva)]
    [EnableRateLimiting(PoliticasDeLimite.Recuperacion)]
    public async Task<IActionResult> Desactivar([FromBody] DesactivarSegundoFactorSolicitud solicitud, CancellationToken cancelacion)
    {
        var resultado = await segundoFactor.DesactivarAsync(
            UsuarioId, User.FindFirstValue(ClaimTypes.Role)!, solicitud.ContrasenaActual, solicitud.Codigo,
            HttpContext.Connection.RemoteIpAddress?.ToString(), cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : NoContent();
    }

    [HttpPost("segundo-factor/confirmar")]
    [Authorize(Policy = Politicas.ActivaOPendienteConfigurar)]
    public async Task<IActionResult> Confirmar([FromBody] CodigoSolicitud solicitud, CancellationToken cancelacion)
    {
        Guid? sesionPendiente = User.FindFirstValue(AutenticacionConfiguracion.TipoDeEstado) == EstadosDeSesion.PendienteConfigurar
            ? Guid.Parse(User.FindFirstValue(AutenticacionConfiguracion.TipoDeSesion)!)
            : null;
        var resultado = await segundoFactor.ConfirmarAsync(
            UsuarioId, sesionPendiente, solicitud.Codigo, HttpContext.Connection.RemoteIpAddress?.ToString(), cancelacion);
        if (resultado.EsFallo)
        {
            return RespuestasDeError.De(resultado.Error!);
        }

        if (sesionPendiente is not null)
        {
            // La sesión pendiente de configurar acaba de pasar a activa: la cookie deja de vencer a los 10 minutos.
            await CookieDeSesion.RenovarVencimientoAsync(HttpContext, sesiones, cancelacion);
        }

        return Ok(new CodigosDeRecuperacionRespuesta(resultado.Valor));
    }

    /// <summary>
    /// Activa el perfil de administrado (la casilla) de una cuenta de personal (FR-010): exige aceptar los tres textos legales vigentes.
    /// Quien ya tiene casilla recibe <c>409 casilla_existente</c>.
    /// </summary>
    [HttpPost("casilla/activar")]
    [Authorize(Policy = Politicas.SesionActiva)]
    public async Task<IActionResult> ActivarCasilla(
        [FromBody] ActivarCasillaSolicitud? solicitud, [FromServices] Application.Registro.ICasillas casillas, CancellationToken cancelacion)
    {
        var aceptaciones = solicitud?.Aceptaciones is { } a
            ? new Domain.Identidad.AceptacionesDeRegistro(a.TerminosNotificacionId, a.DatosPersonalesId, a.DeclaracionJuradaId)
            : null;
        var resultado = await casillas.ActivarAsync(UsuarioId, aceptaciones, HttpContext.Connection.RemoteIpAddress?.ToString(), cancelacion);
        return resultado.EsFallo
            ? RespuestasDeError.De(resultado.Error!)
            : Created(
                "/casilla",
                new CasillaRespuesta(resultado.Valor.Estado, resultado.Valor.ActivadaEn, new ContadoresDeCasillaRespuesta(0, 0, 0), []));
    }

    private Guid UsuarioId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
