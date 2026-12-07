using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Expedientes;
using MesaPartes.Application.Notificaciones;
using MesaPartes.Application.Registro;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Casilla electrónica del titular (T097, FR-016, FR-017). No recibe identificadores: la casilla es la de la cuenta de la sesión, dentro
/// de su institución, de modo que nadie puede abrir la de otra persona. Desde el módulo 2 (T254) los contadores cuentan las
/// solicitudes y los documentos del titular; la lista de elementos la arma la pantalla con <c>GET /expedientes</c>. Con la enmienda 20
/// (T408, FR-294) lista y abre las notificaciones de la casilla; la de otro titular responde <c>404</c> igual que una inexistente.
/// </summary>
[ApiController]
[Route("casilla")]
[Authorize(Policy = Politicas.SesionActiva)]
public sealed class CasillaController(
    ICasillas casillas, IContadoresDeCasilla contadores, IMisExpedientes expedientes, INotificaciones notificaciones) : ControllerBase
{
    private Guid UsuarioId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    /// <summary>
    /// Pestaña Avisos (<c>listarNotificaciones</c>): las notificaciones del titular, de la más reciente a la más antigua, de 20 en
    /// 20, con cuántas tiene sin leer. Desde la enmienda 23 (T445) cada una trae el estado de sus avisos por correo y SMS, y la de la
    /// respuesta, la decisión, el motivo si se denegó, el documento firmado y los días hábiles para confirmar.
    /// </summary>
    [HttpGet("notificaciones")]
    [Authorize(Policy = Politicas.AdministradoConCasilla)]
    public async Task<IActionResult> ListarNotificaciones([FromQuery] int? pagina, [FromQuery] string? tipo, CancellationToken cancelacion)
    {
        var resultado = await notificaciones.ListarAsync(UsuarioId, tipo, Math.Max(pagina ?? 1, 1), cancelacion);
        return Ok(new { notificaciones = resultado.Notificaciones, sinLeer = resultado.SinLeer });
    }

    /// <summary><c>abrirNotificacion</c>: registra la primera lectura una sola vez (acuse automático, PA-12).</summary>
    [HttpPost("notificaciones/{notificacionId:guid}/abrir")]
    [Authorize(Policy = Politicas.AdministradoConCasilla)]
    public async Task<IActionResult> AbrirNotificacion(Guid notificacionId, CancellationToken cancelacion)
    {
        var resultado = await notificaciones.AbrirAsync(UsuarioId, notificacionId, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(resultado.Valor);
    }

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
