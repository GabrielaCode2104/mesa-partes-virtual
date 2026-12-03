using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Pagos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Pago del administrado (T273, FR-216 a FR-218, FR-220): iniciar el pago de su expediente y leer el estado guardado. Ninguna
/// acción recibe monto, moneda ni trámite (principio IV, regla de arquitectura 9): salen del expediente en el servidor.
/// </summary>
[ApiController]
[Route("expedientes/{expedienteId:guid}/pagos")]
[Authorize(Policy = Politicas.AdministradoConCasilla)]
public sealed class PagosController(IPagos pagos) : ControllerBase
{
    private Guid UsuarioId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    /// <summary>
    /// <c>iniciarPago</c>: sin cuerpo; si lo trae, no se lee. <c>201</c> con un intento nuevo y <c>200</c> con el intento pendiente
    /// vigente que se reutiliza (T362, FR-277).
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Iniciar(Guid expedienteId, CancellationToken cancelacion)
    {
        var resultado = await pagos.IniciarAsync(UsuarioId, expedienteId, cancelacion);
        if (resultado.EsFallo)
        {
            return RespuestasDeError.De(resultado.Error!);
        }

        return resultado.Valor.Reutilizado ? Ok(resultado.Valor) : Created($"/expedientes/{expedienteId}/pagos/estado", resultado.Valor);
    }

    /// <summary><c>obtenerEstadoDelPago</c>: solo lee lo guardado; nunca confirma un pago por lo que trae el navegador (FR-220).</summary>
    [HttpGet("estado")]
    public async Task<IActionResult> Estado(Guid expedienteId, CancellationToken cancelacion)
    {
        var resultado = await pagos.ObtenerEstadoAsync(UsuarioId, expedienteId, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(resultado.Valor);
    }
}
