using MesaPartes.Api.Contratos;
using MesaPartes.Application.Tramites;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Catálogo público de trámites de la institución del subdominio (FR-205, FR-274): no necesita sesión, trae solo los trámites
/// activos y nunca la ruta interna. Un trámite inactivo o de otra institución responde <c>404</c>. El rótulo «TUPA» o «Tarifario»
/// lo resuelve la interfaz con el tipo de la institución de <c>GET /institucion/actual</c>.
/// </summary>
[ApiController]
[Route("tramites")]
[AllowAnonymous]
public sealed class TramitesController(ITramites tramites) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Listar(CancellationToken cancelacion)
        => Ok(new { tramites = (await tramites.CatalogoPublicoAsync(cancelacion)).Tramites });

    [HttpGet("{tramiteId:guid}")]
    public async Task<IActionResult> Obtener(Guid tramiteId, CancellationToken cancelacion)
    {
        var resultado = await tramites.ObtenerPublicoAsync(tramiteId, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(resultado.Valor);
    }
}
