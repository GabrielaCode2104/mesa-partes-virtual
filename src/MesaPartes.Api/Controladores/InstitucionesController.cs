using MesaPartes.Api.Contratos;
using MesaPartes.Application.Instituciones;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Identidad pública de la institución del subdominio (T082, FR-004, FR-005). No requiere sesión. El subdominio inexistente
/// (<c>404 institucion_no_encontrada</c>) y la institución desactivada (<c>403 institucion_no_disponible</c>) los resuelve antes el
/// middleware de resolución de institución, sin llegar aquí.
/// </summary>
[ApiController]
[Route("institucion")]
[AllowAnonymous]
public sealed class InstitucionesController(IInstituciones instituciones) : ControllerBase
{
    [HttpGet("actual")]
    public async Task<IActionResult> Actual(CancellationToken cancelacion)
    {
        var resultado = await instituciones.ObtenerIdentidadActualAsync(cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(resultado.Valor);
    }
}
