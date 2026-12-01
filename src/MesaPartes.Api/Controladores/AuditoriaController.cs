using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Auditoria;
using MesaPartes.Domain.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Lista de auditoría de la institución (T125, FR-036): del evento más reciente al más antiguo, con filtros por acción y fechas y
/// páginas de 20. Solo el administrador de la institución; nunca muestra eventos de otra institución ni datos personales.
/// </summary>
[ApiController]
[Route("admin/auditoria")]
[Authorize(Policy = Politicas.SesionActiva)]
[Authorize(Roles = Roles.AdministradorDeInstitucion)]
public sealed class AuditoriaController(IConsultaDeAuditoria consulta) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(
        [FromQuery] string? accion,
        [FromQuery] DateTimeOffset? desde,
        [FromQuery] DateTimeOffset? hasta,
        [FromQuery] int pagina = 1,
        CancellationToken cancelacion = default)
    {
        var usuarioActual = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var resultado = await consulta.ListarAsync(accion, desde, hasta, pagina, usuarioActual, cancelacion);
        if (resultado.EsFallo)
        {
            return RespuestasDeError.De(resultado.Error!);
        }

        var datos = resultado.Valor;
        return Ok(new PaginaDeAuditoriaRespuesta(
            datos.Pagina,
            datos.TotalPaginas,
            [.. datos.Eventos.Select(e => new EventoDeAuditoriaRespuesta(
                e.Id, e.OcurrioEn, e.Accion, e.ActorRol, e.EntidadTipo, e.EntidadId, e.Resultado, e.Motivo, e.EntidadNombre, e.EntidadEsUsted))]));
    }
}
