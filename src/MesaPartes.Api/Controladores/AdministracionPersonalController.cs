using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Administracion;
using MesaPartes.Domain.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Administración del personal de la institución por su administrador (FR-023, FR-028, FR-029): lista, alta (invitación), modificación,
/// baja, restablecimiento del segundo factor y búsqueda de administrados por DNI. Solo con sesión activa de administrador de la
/// institución.
/// </summary>
[ApiController]
[Route("admin")]
[Authorize(Policy = Politicas.SesionActiva)]
[Authorize(Roles = Roles.AdministradorDeInstitucion)]
public sealed class AdministracionPersonalController(
    IPersonal personal, IBusquedaDeAdministrados busqueda, IRestablecimientosDeSegundoFactor restablecimientos) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private string? Ip => HttpContext.Connection.RemoteIpAddress?.ToString();

    /// <summary>Invitados, activos y de baja; la lista llega ordenada desde la API, en memoria, porque los nombres están cifrados.</summary>
    [HttpGet("personal")]
    public async Task<IActionResult> Listar(CancellationToken cancelacion)
        => Ok((await personal.ListarAsync(Actor, cancelacion)).Select(Contrato));

    [HttpPost("personal")]
    public async Task<IActionResult> Invitar([FromBody] InvitarPersonalSolicitud? solicitud, CancellationToken cancelacion)
    {
        var resultado = await personal.InvitarAsync(
            Actor, solicitud?.Nombres, solicitud?.Correo, solicitud?.Rol, solicitud?.AreaId, Ip, cancelacion);
        return resultado.EsFallo
            ? RespuestasDeError.De(resultado.Error!)
            : Created($"/admin/personal/{resultado.Valor.UsuarioId}", Contrato(resultado.Valor));
    }

    [HttpPut("personal/{usuarioId:guid}")]
    public async Task<IActionResult> Modificar(Guid usuarioId, [FromBody] ModificarPersonalSolicitud? solicitud, CancellationToken cancelacion)
    {
        var resultado = await personal.ModificarAsync(Actor, usuarioId, solicitud?.Rol, solicitud?.AreaId, Ip, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(Contrato(resultado.Valor));
    }

    /// <summary>Da de baja al personal: conserva el historial, el perfil de administrado y la casilla; revoca sus sesiones.</summary>
    [HttpPost("personal/{usuarioId:guid}/baja")]
    public async Task<IActionResult> DarDeBaja(Guid usuarioId, CancellationToken cancelacion)
    {
        var resultado = await personal.DarDeBajaAsync(Actor, usuarioId, Ip, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : NoContent();
    }

    /// <summary>
    /// Restablece el segundo factor del personal o de un administrado que lo solicita personalmente (en ese caso la referencia es
    /// obligatoria). No aplica al administrador de la institución. Queda en la auditoría.
    /// </summary>
    [HttpPost("personal/{usuarioId:guid}/restablecer-segundo-factor")]
    public async Task<IActionResult> RestablecerSegundoFactor(
        Guid usuarioId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RestablecerSegundoFactorSolicitud? solicitud,
        CancellationToken cancelacion)
    {
        var resultado = await restablecimientos.RestablecerDePersonalOAdministradoAsync(
            Actor, usuarioId, solicitud?.ReferenciaSolicitud, Ip, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : NoContent();
    }

    /// <summary>
    /// Busca a un administrado por DNI exacto, solo para restablecerle el segundo factor. El DNI viaja únicamente en el cuerpo (no en la
    /// ruta ni en la consulta, RNF-12), con límite de solicitudes y auditoría de cada búsqueda.
    /// </summary>
    [HttpPost("administrados/buscar")]
    [EnableRateLimiting(PoliticasDeLimite.BusquedaDeAdministrados)]
    public async Task<IActionResult> BuscarAdministrado(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] BuscarAdministradoSolicitud? solicitud, CancellationToken cancelacion)
    {
        var resultado = await busqueda.BuscarAsync(Actor, solicitud?.Dni, Ip, cancelacion);
        return resultado.EsFallo
            ? RespuestasDeError.De(resultado.Error!)
            : Ok(new AdministradoEncontradoRespuesta(
                resultado.Valor.UsuarioId, resultado.Valor.Nombres, resultado.Valor.DniEnmascarado, resultado.Valor.SegundoFactorActivo));
    }

    private static PersonalResumenRespuesta Contrato(PersonalVista p) => new(p.UsuarioId, p.Nombres, p.Rol, p.AreaId, p.AreaNombre, p.Estado, p.SegundoFactorActivo, p.EsUsted);
}
