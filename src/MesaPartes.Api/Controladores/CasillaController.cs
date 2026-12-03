using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Expedientes;
using MesaPartes.Application.Registro;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Casilla electrónica del titular (T097, FR-016, FR-017). No recibe identificadores: la casilla es la de la cuenta de la sesión, dentro
/// de su institución, de modo que nadie puede abrir la de otra persona. Desde el módulo 2 (T254) los contadores cuentan las
/// solicitudes y los documentos del titular; la lista de elementos la arma la pantalla con <c>GET /expedientes</c>.
/// </summary>
[ApiController]
[Route("casilla")]
[Authorize(Policy = Politicas.SesionActiva)]
public sealed class CasillaController(ICasillas casillas, IContadoresDeCasilla contadores, IMisExpedientes expedientes) : ControllerBase
{
    /// <summary>Pestaña Documentos (T366, FR-280): las constancias del titular, de la más reciente a la más antigua.</summary>
    [HttpGet("constancias")]
    [Authorize(Policy = Politicas.AdministradoConCasilla)]
    public async Task<IActionResult> MisConstancias(CancellationToken cancelacion)
    {
        var usuarioId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        return Ok(new { constancias = await expedientes.MisConstanciasAsync(usuarioId, cancelacion) });
    }

    [HttpGet]
    public async Task<IActionResult> Obtener(CancellationToken cancelacion)
    {
        var usuarioId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var resultado = await casillas.ObtenerAsync(usuarioId, cancelacion);
        if (resultado.EsFallo)
        {
            return RespuestasDeError.De(resultado.Error!);
        }

        var cuenta = await contadores.DelTitularAsync(usuarioId, cancelacion);
        return Ok(new CasillaRespuesta(
            resultado.Valor.Estado,
            resultado.Valor.ActivadaEn,
            new ContadoresDeCasillaRespuesta(cuenta.Notificaciones, cuenta.Solicitudes, cuenta.Documentos),
            []));
    }
}
