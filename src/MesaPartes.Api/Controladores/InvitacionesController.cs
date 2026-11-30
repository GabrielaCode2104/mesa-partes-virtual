using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Administracion;
using MesaPartes.Domain.Seguridad;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Activación de invitaciones (T065, T123, FR-001, FR-028, FR-044, FR-048). El token viaja siempre en el cuerpo, nunca en la ruta
/// ni en la consulta. Para una cuenta que ya existe en la institución la activación exige su sesión activa.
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
        // El endpoint es anónimo, pero una cuenta que ya existe en la institución solo activa con su sesión activa (FR-048):
        // se lee la sesión si la hay; una sesión pendiente del segundo factor cuenta como sin sesión.
        var autenticacion = await HttpContext.AuthenticateAsync(AutenticacionConfiguracion.Esquema);
        SesionDeActivacion? sesion = null;
        if (autenticacion.Succeeded
            && autenticacion.Principal?.FindFirstValue(AutenticacionConfiguracion.TipoDeEstado) == EstadosDeSesion.Activa
            && Guid.TryParse(autenticacion.Principal.FindFirstValue(ClaimTypes.NameIdentifier), out var usuarioId)
            && Guid.TryParse(autenticacion.Principal.FindFirstValue(AutenticacionConfiguracion.TipoDeSesion), out var sesionId))
        {
            sesion = new SesionDeActivacion(usuarioId, sesionId);
        }

        var resultado = await invitaciones.ActivarConSesionAsync(
            new ActivacionDeInvitacion(
                solicitud.Token, solicitud.Dni, solicitud.Celular, solicitud.Contrasena, solicitud.CodigoCorreo, solicitud.CodigoCelular),
            sesion,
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
