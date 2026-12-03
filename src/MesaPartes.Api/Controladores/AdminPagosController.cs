using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Pagos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Credenciales de Mercado Pago de la institución (T273, FR-223): solo el administrador de la institución. Nunca se devuelven el
/// token ni la firma secreta; solo si están configuradas, el modo y los últimos 4 caracteres del token.
/// </summary>
[ApiController]
[Route("admin/pagos/credenciales")]
[Authorize(Policy = Politicas.AdministradorDeInstitucion)]
public sealed class AdminPagosController(ICredencialesDePago credenciales) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private string Rol => User.FindFirstValue(ClaimTypes.Role)!;

    [HttpGet]
    public async Task<IActionResult> Obtener(CancellationToken cancelacion)
    {
        var resultado = await credenciales.ObtenerEstadoAsync(Rol, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(resultado.Valor);
    }

    [HttpPut]
    public async Task<IActionResult> Guardar([FromBody] EntradaDeCredencialesDePago entrada, CancellationToken cancelacion)
    {
        var resultado = await credenciales.GuardarAsync(Actor, Rol, entrada, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(resultado.Valor);
    }
}
