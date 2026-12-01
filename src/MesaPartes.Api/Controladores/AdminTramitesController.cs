using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Tramites;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Administración del catálogo de trámites por el administrador de la institución (FR-201 a FR-206, FR-260, FR-271): todo es de la
/// institución de la sesión, nunca se recibe un identificador de institución. Los errores de validación llevan un código por campo.
/// </summary>
[ApiController]
[Route("admin")]
[Authorize(Policy = Politicas.AdministradorDeInstitucion)]
public sealed class AdminTramitesController(ITramites tramites, CargarTupaDeEjemplo semilla) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private string? Ip => HttpContext.Connection.RemoteIpAddress?.ToString();

    [HttpGet("tramites")]
    public async Task<IActionResult> Listar(CancellationToken cancelacion)
        => Ok(new { tramites = await tramites.ListarAdminAsync(cancelacion) });

    [HttpGet("tramites/{tramiteId:guid}")]
    public async Task<IActionResult> Obtener(Guid tramiteId, CancellationToken cancelacion)
    {
        var resultado = await tramites.ObtenerAdminAsync(tramiteId, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(resultado.Valor);
    }

    [HttpPost("tramites")]
    public async Task<IActionResult> Crear([FromBody] EntradaDeTramite entrada, CancellationToken cancelacion)
    {
        var resultado = await tramites.CrearAsync(Actor, entrada, Ip, cancelacion);
        return resultado.EsFallo
            ? RespuestasDeError.De(resultado.Error!)
            : Created($"/admin/tramites/{resultado.Valor.Tramite.Id}", TramiteGuardadoRespuesta.De(resultado.Valor));
    }

    [HttpPut("tramites/{tramiteId:guid}")]
    public async Task<IActionResult> Editar(Guid tramiteId, [FromBody] EntradaDeTramite entrada, CancellationToken cancelacion)
    {
        var resultado = await tramites.EditarAsync(Actor, tramiteId, entrada, Ip, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(TramiteGuardadoRespuesta.De(resultado.Valor));
    }

    [HttpPost("tramites/{tramiteId:guid}/activar")]
    public async Task<IActionResult> Activar(Guid tramiteId, CancellationToken cancelacion)
    {
        var resultado = await tramites.ActivarAsync(Actor, tramiteId, Ip, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(resultado.Valor);
    }

    [HttpPost("tramites/{tramiteId:guid}/desactivar")]
    public async Task<IActionResult> Desactivar(Guid tramiteId, CancellationToken cancelacion)
    {
        var resultado = await tramites.DesactivarAsync(Actor, tramiteId, Ip, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(resultado.Valor);
    }

    [HttpPost("tramites/semilla")]
    public async Task<IActionResult> CargarTupaDeEjemplo(CancellationToken cancelacion)
    {
        var resultado = await semilla.EjecutarAsync(Actor, Ip, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(resultado.Valor);
    }

    [HttpGet("configuracion-tramites")]
    public async Task<IActionResult> ObtenerConfiguracion(CancellationToken cancelacion)
        => Ok(await tramites.ObtenerConfiguracionAsync(cancelacion));

    [HttpPut("configuracion-tramites")]
    public async Task<IActionResult> ActualizarConfiguracion([FromBody] ConfiguracionDeTramites configuracion, CancellationToken cancelacion)
    {
        var resultado = await tramites.ActualizarConfiguracionAsync(Actor, configuracion, Ip, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(resultado.Valor);
    }
}
