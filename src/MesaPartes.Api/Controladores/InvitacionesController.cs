using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Administracion;
using MesaPartes.Domain.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Activación de invitaciones para cuentas nuevas (T065, FR-001, FR-028, FR-044). El token viaja siempre en el cuerpo, nunca
/// en la ruta ni en la consulta. La ruta de una cuenta que ya existe en la institución la agrega T123.
/// </summary>
[ApiController]
[Route("invitaciones")]
[AllowAnonymous]
public sealed class InvitacionesController(IInvitaciones invitaciones) : ControllerBase
{
    [HttpPost("consultar")]
    [EnableRateLimiting(PoliticasDeLimite.Registro)]
    public async Task<IActionResult> Consultar([FromBody] TokenSolicitud solicitud, CancellationToken cancelacion)
    {
        var resultado = await invitaciones.ConsultarAsync(solicitud.Token, cancelacion);
        if (resultado.EsFallo)
        {
            return RespuestasDeError.De(resultado.Error!);
        }

        var datos = resultado.Valor;
        return Ok(new InvitacionRespuesta(
            datos.Institucion, datos.Rol, datos.Nombres, datos.CorreoEnmascarado, datos.RequiereDatosPersonales, datos.RequiereSesion));
    }

    [HttpPost("codigos")]
    [EnableRateLimiting(PoliticasDeLimite.Codigos)]
    public async Task<IActionResult> EnviarCodigos([FromBody] SolicitarCodigosSolicitud solicitud, CancellationToken cancelacion)
    {
        var resultado = await invitaciones.EnviarCodigosAsync(
            solicitud.Token, solicitud.Dni, solicitud.Celular, HttpContext.Connection.RemoteIpAddress?.ToString(), cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Accepted(resultado.Valor);
    }

    [HttpPost("activar")]
    [EnableRateLimiting(PoliticasDeLimite.Registro)]
    public async Task<IActionResult> Activar([FromBody] ActivarInvitacionSolicitud solicitud, CancellationToken cancelacion)
    {
        var resultado = await invitaciones.ActivarAsync(
            new ActivacionDeInvitacion(
                solicitud.Token, solicitud.Dni, solicitud.Celular, solicitud.Contrasena, solicitud.CodigoCorreo, solicitud.CodigoCelular),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancelacion);
        if (resultado.EsFallo)
        {
            return RespuestasDeError.De(resultado.Error!);
        }

        var inicio = resultado.Valor;
        CookieDeSesion.Escribir(Response, inicio.Sesion.Cookie, inicio.Sesion.ExpiraAbsoluta);
        return Created(
            string.Empty,
            new SesionActualRespuesta(
                inicio.Estado == EstadosDeSesion.PendienteConfigurar ? "pendiente_configurar_segundo_factor" : inicio.Estado,
                [inicio.Rol], null, null));
    }
}
