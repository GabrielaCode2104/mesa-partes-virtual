using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Cuenta;
using MesaPartes.Domain.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>Configuración del segundo factor de la propia cuenta (T063, FR-021 a FR-023).</summary>
[ApiController]
[Route("cuenta")]
public sealed class CuentaController(ISegundoFactorDeCuenta segundoFactor, ISesiones sesiones) : ControllerBase
{
    [HttpPost("segundo-factor")]
    [Authorize(Policy = Politicas.ActivaOPendienteConfigurar)]
    public async Task<IActionResult> IniciarConfiguracion(CancellationToken cancelacion)
    {
        var resultado = await segundoFactor.IniciarConfiguracionAsync(UsuarioId, cancelacion);
        return resultado.EsFallo
            ? RespuestasDeError.De(resultado.Error!)
            : Ok(new { claveManual = resultado.Valor.ClaveManual, uriOtpauth = resultado.Valor.UriOtpauth });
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

    private Guid UsuarioId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
