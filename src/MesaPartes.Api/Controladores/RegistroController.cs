using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Registro;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Registro de un administrado en la institución del subdominio (T097, FR-007 a FR-015, FR-038, FR-039). Los endpoints son anónimos
/// y limitados por solicitudes; los códigos de verificación se envían por correo y SMS (en desarrollo, al buzón de
/// <c>/dev/mensajes</c>) y nunca vuelven en las respuestas.
/// </summary>
[ApiController]
[AllowAnonymous]
public sealed class RegistroController(IRegistroDeAdministrados registro) : ControllerBase
{
    private string? Ip => HttpContext.Connection.RemoteIpAddress?.ToString();

    [HttpGet("textos-legales")]
    public async Task<IActionResult> ListarTextosLegales(CancellationToken cancelacion)
        => Ok((await registro.ListarTextosAsync(cancelacion)).Select(t => new TextoLegalRespuesta(t.Id, t.Tipo, t.Version, t.Titulo, t.Contenido)));

    /// <summary>Primer paso del registro (FR-049): comprueba formato, DNI y correo sin crear nada; con el mismo límite que el registro.</summary>
    [HttpPost("registro/validar-datos")]
    [EnableRateLimiting(PoliticasDeLimite.Registro)]
    public async Task<IActionResult> ValidarDatos([FromBody] ValidarDatosDeRegistroSolicitud solicitud, CancellationToken cancelacion)
    {
        var resultado = await registro.ValidarDatosAsync(
            new DatosDelPrimerPaso(solicitud.Dni, solicitud.Nombres, solicitud.Correo, solicitud.Celular), Ip, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : NoContent();
    }

    [HttpPost("registro")]
    [EnableRateLimiting(PoliticasDeLimite.Registro)]
    public async Task<IActionResult> Iniciar([FromBody] IniciarRegistroSolicitud solicitud, CancellationToken cancelacion)
    {
        var aceptaciones = solicitud.Aceptaciones is { } a
            ? new AceptacionesDeRegistro(a.TerminosNotificacionId, a.DatosPersonalesId, a.DeclaracionJuradaId)
            : null;
        var resultado = await registro.IniciarAsync(
            new SolicitudDeRegistro(solicitud.Dni, solicitud.Nombres, solicitud.Correo, solicitud.Celular, solicitud.Contrasena, aceptaciones),
            Ip,
            cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Accepted(resultado.Valor);
    }

    [HttpPost("registro/{registroId:guid}/verificar")]
    [EnableRateLimiting(PoliticasDeLimite.Codigos)]
    public async Task<IActionResult> Verificar(Guid registroId, [FromBody] VerificarRegistroSolicitud solicitud, CancellationToken cancelacion)
    {
        var resultado = await registro.VerificarAsync(registroId, solicitud.CodigoCorreo, solicitud.CodigoCelular, Ip, cancelacion);
        if (resultado.EsFallo)
        {
            return RespuestasDeError.De(resultado.Error!);
        }

        var inicio = resultado.Valor;
        CookieDeSesion.Escribir(Response, inicio.Sesion.Cookie, inicio.Sesion.ExpiraAbsoluta);
        return Created(string.Empty, new SesionActualRespuesta(inicio.Estado, [inicio.Rol], null, null));
    }

    [HttpPost("registro/{registroId:guid}/reenviar")]
    [EnableRateLimiting(PoliticasDeLimite.Codigos)]
    public async Task<IActionResult> Reenviar(Guid registroId, [FromBody] ReenviarCodigoSolicitud solicitud, CancellationToken cancelacion)
    {
        var resultado = await registro.ReenviarAsync(registroId, solicitud.Canal ?? string.Empty, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Accepted(new EsperaReenvioRespuesta(resultado.Valor));
    }
}
