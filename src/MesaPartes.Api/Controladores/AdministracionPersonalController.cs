using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Administracion;
using MesaPartes.Domain.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Administración del personal de la institución por su administrador (FR-023, FR-028). Solo con sesión activa de administrador de la
/// institución. T114 agrega el restablecimiento del segundo factor; las altas, modificaciones y bajas llegan con T125.
/// </summary>
[ApiController]
[Route("admin/personal")]
[Authorize(Policy = Politicas.SesionActiva)]
[Authorize(Roles = Roles.AdministradorDeInstitucion)]
public sealed class AdministracionPersonalController(IRestablecimientosDeSegundoFactor restablecimientos) : ControllerBase
{
    /// <summary>
    /// Restablece el segundo factor del personal o de un administrado que lo solicita personalmente (en ese caso la referencia es
    /// obligatoria). No aplica al administrador de la institución. Queda en la auditoría.
    /// </summary>
    [HttpPost("{usuarioId:guid}/restablecer-segundo-factor")]
    public async Task<IActionResult> RestablecerSegundoFactor(
        Guid usuarioId,
        [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] RestablecerSegundoFactorSolicitud? solicitud,
        CancellationToken cancelacion)
    {
        var resultado = await restablecimientos.RestablecerDePersonalOAdministradoAsync(
            Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!),
            usuarioId,
            solicitud?.ReferenciaSolicitud,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : NoContent();
    }
}
