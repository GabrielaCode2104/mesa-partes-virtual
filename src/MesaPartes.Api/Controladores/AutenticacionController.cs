using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Domain.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MesaPartes.Api.Controladores;

/// <summary>Inicio y cierre de sesión y segundo factor (T063, FR-018, FR-020 a FR-023, FR-043).</summary>
[ApiController]
[Route("auth")]
public sealed class AutenticacionController(IAutenticacion autenticacion, ISesiones sesiones) : ControllerBase
{
    [HttpPost("iniciar-sesion")]
    [AllowAnonymous]
    [EnableRateLimiting(PoliticasDeLimite.InicioDeSesion)]
    public async Task<IActionResult> IniciarSesion([FromBody] IniciarSesionSolicitud solicitud, CancellationToken cancelacion)
    {
        var resultado = await autenticacion.IniciarSesionAsync(solicitud.Dni, solicitud.Contrasena, Ip, cancelacion);
        if (resultado.EsFallo)
        {
            return RespuestasDeError.De(resultado.Error!);
        }

        var inicio = resultado.Valor;
        CookieDeSesion.Escribir(Response, inicio.Sesion.Cookie, inicio.Sesion.ExpiraAbsoluta);
        var nombres = inicio.Estado == EstadosDeSesion.Activa ? await autenticacion.ObtenerNombresAsync(inicio.UsuarioId, cancelacion) : null;
        return Ok(new SesionActualRespuesta(EstadoDelContrato(inicio.Estado), [inicio.Rol], nombres, null));
    }

    [HttpPost("segundo-factor")]
    [Authorize(Policy = Politicas.PendienteSegundoFactor)]
    public async Task<IActionResult> VerificarSegundoFactor([FromBody] CodigoSolicitud solicitud, CancellationToken cancelacion)
    {
        var resultado = await autenticacion.VerificarSegundoFactorAsync(SesionId, UsuarioId, solicitud.Codigo, Ip, cancelacion);
        if (resultado.EsFallo)
        {
            return RespuestasDeError.De(resultado.Error!);
        }

        // La sesión ya es activa: la cookie deja de vencer con la vigencia corta de la sesión pendiente.
        await CookieDeSesion.RenovarVencimientoAsync(HttpContext, sesiones, cancelacion);
        return Ok(await DescribirAsync(EstadosDeSesion.Activa, cancelacion));
    }

    [HttpPost("segundo-factor/recuperacion")]
    [Authorize(Policy = Politicas.PendienteSegundoFactor)]
    public async Task<IActionResult> UsarCodigoDeRecuperacion([FromBody] CodigoDeRecuperacionSolicitud solicitud, CancellationToken cancelacion)
    {
        var resultado = await autenticacion.UsarCodigoDeRecuperacionAsync(SesionId, UsuarioId, solicitud.CodigoRecuperacion, Ip, cancelacion);
        return resultado.EsFallo
            ? RespuestasDeError.De(resultado.Error!)
            : Ok(await DescribirAsync(EstadosDeSesion.PendienteConfigurar, cancelacion));
    }

    /// <summary>Responde siempre 202, exista o no el correo (FR-019): no revela qué cuentas existen.</summary>
    [HttpPost("contrasena/olvide")]
    [AllowAnonymous]
    [EnableRateLimiting(PoliticasDeLimite.Recuperacion)]
    public async Task<IActionResult> OlvideContrasena(
        [FromBody] OlvideContrasenaSolicitud solicitud, [FromServices] IRecuperacionDeContrasena recuperacion, CancellationToken cancelacion)
    {
        await recuperacion.SolicitarAsync(solicitud.Correo, Ip, cancelacion);
        return Accepted();
    }

    [HttpPost("contrasena/restablecer")]
    [AllowAnonymous]
    [EnableRateLimiting(PoliticasDeLimite.Recuperacion)]
    public async Task<IActionResult> RestablecerContrasena(
        [FromBody] RestablecerContrasenaSolicitud solicitud, [FromServices] IRecuperacionDeContrasena recuperacion, CancellationToken cancelacion)
    {
        var resultado = await recuperacion.RestablecerAsync(solicitud.Token, solicitud.ContrasenaNueva, Ip, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : NoContent();
    }

    [HttpPost("cerrar-sesion")]
    [Authorize(Policy = Politicas.CualquierSesion)]
    public async Task<IActionResult> CerrarSesion(CancellationToken cancelacion)
    {
        await autenticacion.CerrarSesionAsync(SesionId, UsuarioId, Ip, cancelacion);
        CookieDeSesion.Borrar(Response);
        return NoContent();
    }

    [HttpGet("sesion")]
    [Authorize(Policy = Politicas.CualquierSesion)]
    public async Task<IActionResult> ObtenerSesion(CancellationToken cancelacion)
        => Ok(await DescribirAsync(User.FindFirstValue(AutenticacionConfiguracion.TipoDeEstado)!, cancelacion));

    private string? Ip => HttpContext.Connection.RemoteIpAddress?.ToString();

    private Guid UsuarioId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private Guid SesionId => Guid.Parse(User.FindFirstValue(AutenticacionConfiguracion.TipoDeSesion)!);

    private async Task<SesionActualRespuesta> DescribirAsync(string estado, CancellationToken cancelacion)
    {
        var nombres = estado == EstadosDeSesion.Activa ? await autenticacion.ObtenerNombresAsync(UsuarioId, cancelacion) : null;
        var expira = DateTimeOffset.TryParse(
            User.FindFirstValue(AutenticacionConfiguracion.TipoDeExpiracion), System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var valor) ? valor : (DateTimeOffset?)null;
        return new SesionActualRespuesta(EstadoDelContrato(estado), [User.FindFirstValue(ClaimTypes.Role)!], nombres, expira);
    }

    /// <summary>El contrato nombra <c>pendiente_configurar_segundo_factor</c> al estado interno <c>pendiente_configurar</c>.</summary>
    private static string EstadoDelContrato(string estado)
        => estado == EstadosDeSesion.PendienteConfigurar ? "pendiente_configurar_segundo_factor" : estado;
}
