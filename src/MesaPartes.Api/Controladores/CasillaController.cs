using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Registro;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Casilla electrónica del titular (T097, FR-016, FR-017). No recibe identificadores: la casilla es la de la cuenta de la sesión, dentro
/// de su institución, de modo que nadie puede abrir la de otra persona. En el módulo 1 la bandeja está vacía.
/// </summary>
[ApiController]
[Route("casilla")]
[Authorize(Policy = Politicas.SesionActiva)]
public sealed class CasillaController(ICasillas casillas) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Obtener(CancellationToken cancelacion)
    {
        var usuarioId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var resultado = await casillas.ObtenerAsync(usuarioId, cancelacion);
        return resultado.EsFallo
            ? RespuestasDeError.De(resultado.Error!)
            : Ok(new CasillaRespuesta(resultado.Valor.Estado, resultado.Valor.ActivadaEn, new ContadoresDeCasillaRespuesta(0, 0, 0), []));
    }
}
