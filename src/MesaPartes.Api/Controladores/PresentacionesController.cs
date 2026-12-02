using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Presentacion;
using MesaPartes.Domain.Compartido;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Presentación del trámite (T252, FR-207 a FR-214): solo para quien tiene casilla activa en la institución. El borrador es siempre
/// de la cuenta de la sesión; uno ajeno, vencido o de otra institución responde <c>404</c>. Los documentos llegan en multipart y el
/// formato se decide por su firma de bytes; el envío exige <c>Idempotency-Key</c> y un reintento devuelve el mismo expediente.
/// </summary>
[ApiController]
[Route("presentaciones/borradores")]
[Authorize(Policy = Politicas.AdministradoConCasilla)]
public sealed class PresentacionesController(IPresentacion presentacion) : ControllerBase
{
    /// <summary>Límite del cuerpo de la subida: un archivo de 5 MB más el margen del multipart; lo demás lo decide el caso de uso.</summary>
    private const long LimiteDeLaSubida = 6 * 1024 * 1024;

    private Guid UsuarioId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private string? Ip => HttpContext.Connection.RemoteIpAddress?.ToString();

    [HttpPost]
    public async Task<IActionResult> Crear([FromBody] EntradaDeBorrador solicitud, CancellationToken cancelacion)
    {
        var resultado = await presentacion.CrearBorradorAsync(UsuarioId, solicitud, cancelacion);
        return resultado.EsFallo
            ? RespuestasDeError.De(resultado.Error!)
            : Created($"/presentaciones/borradores/{resultado.Valor.Id}", resultado.Valor);
    }

    [HttpGet("{borradorId:guid}")]
    public async Task<IActionResult> Obtener(Guid borradorId, CancellationToken cancelacion)
    {
        var resultado = await presentacion.ObtenerBorradorAsync(UsuarioId, borradorId, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(resultado.Valor);
    }

    [HttpPost("{borradorId:guid}/adjuntos")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(LimiteDeLaSubida)]
    public async Task<IActionResult> SubirAdjunto(Guid borradorId, IFormFile? archivo, [FromForm] Guid? requisitoId, CancellationToken cancelacion)
    {
        if (archivo is null || archivo.Length == 0)
        {
            return RespuestasDeError.De(ErrorDeDominio.Validacion("validacion", "Elija el archivo que quiere adjuntar."));
        }

        await using var flujo = archivo.OpenReadStream();
        using var memoria = new MemoryStream((int)archivo.Length);
        await flujo.CopyToAsync(memoria, cancelacion);
        var resultado = await presentacion.SubirAdjuntoAsync(
            UsuarioId, borradorId, requisitoId, archivo.FileName, memoria.GetBuffer().AsMemory(0, (int)memoria.Length), cancelacion);
        return resultado.EsFallo
            ? RespuestasDeError.De(resultado.Error!)
            : Created($"/presentaciones/borradores/{borradorId}/adjuntos/{resultado.Valor.Id}", resultado.Valor);
    }

    [HttpDelete("{borradorId:guid}/adjuntos/{adjuntoId:guid}")]
    public async Task<IActionResult> QuitarAdjunto(Guid borradorId, Guid adjuntoId, CancellationToken cancelacion)
    {
        var resultado = await presentacion.QuitarAdjuntoAsync(UsuarioId, borradorId, adjuntoId, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : NoContent();
    }

    [HttpPost("{borradorId:guid}/enviar")]
    public async Task<IActionResult> Enviar(
        Guid borradorId, [FromHeader(Name = "Idempotency-Key")] string? claveDeSolicitud, [FromBody] EnviarBorradorSolicitud solicitud,
        CancellationToken cancelacion)
    {
        if (!Guid.TryParse(claveDeSolicitud, out var clave) || clave == Guid.Empty)
        {
            return RespuestasDePresentacion.SinClaveDeSolicitud();
        }

        var resultado = await presentacion.EnviarAsync(UsuarioId, borradorId, clave, solicitud?.DeclaracionDeVeracidad == true, Ip, cancelacion);
        if (resultado.EsFallo)
        {
            return RespuestasDeError.De(resultado.Error!);
        }

        var expediente = resultado.Valor.Expediente;
        return resultado.Valor.YaExistia ? Ok(expediente) : Created($"/expedientes/{expediente.Id}", expediente);
    }
}
