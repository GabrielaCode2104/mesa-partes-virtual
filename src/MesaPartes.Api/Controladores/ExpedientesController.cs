using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Expedientes;
using MesaPartes.Domain.Compartido;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Expedientes del administrado (T252, FR-211, FR-214, FR-215, FR-233, FR-244): solo los suyos, dentro de la institución activa; uno
/// ajeno o de otra institución responde <c>404</c> sin revelar si existe. El seguimiento no trae comentarios internos ni personal y
/// las constancias no traen datos personales. La descarga de un documento la puede hacer también el personal con acceso.
/// </summary>
[ApiController]
public sealed class ExpedientesController(IMisExpedientes expedientes, ISubsanacion subsanacion) : ControllerBase
{
    /// <summary>Límite del cuerpo de la subida: un archivo de 5 MB más el margen del multipart; lo demás lo decide el caso de uso.</summary>
    private const long LimiteDeLaSubida = 6 * 1024 * 1024;

    private Guid UsuarioId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet("expedientes")]
    [Authorize(Policy = Politicas.AdministradoConCasilla)]
    public async Task<IActionResult> Listar([FromQuery] int? pagina, CancellationToken cancelacion)
    {
        var resultado = await expedientes.ListarAsync(UsuarioId, Math.Max(pagina ?? 1, 1), cancelacion);
        return Ok(new { expedientes = resultado.Expedientes, total = resultado.Total });
    }

    [HttpGet("expedientes/{expedienteId:guid}")]
    [Authorize(Policy = Politicas.AdministradoConCasilla)]
    public async Task<IActionResult> Obtener(Guid expedienteId, CancellationToken cancelacion)
    {
        var resultado = await expedientes.ObtenerAsync(UsuarioId, expedienteId, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(ExpedienteDelAdministradoRespuesta.De(resultado.Valor));
    }

    /// <summary>Subida de un documento corregido (T290, FR-231): solo con una observación pendiente y en plazo.</summary>
    [HttpPost("expedientes/{expedienteId:guid}/adjuntos")]
    [Authorize(Policy = Politicas.AdministradoConCasilla)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(LimiteDeLaSubida)]
    public async Task<IActionResult> SubirCorreccion(
        Guid expedienteId, IFormFile? archivo, [FromForm] Guid? requisitoId, CancellationToken cancelacion)
    {
        if (archivo is null || archivo.Length == 0)
        {
            return RespuestasDeError.De(ErrorDeDominio.Validacion("validacion", "Elija el documento corregido que quiere adjuntar."));
        }

        await using var flujo = archivo.OpenReadStream();
        using var memoria = new MemoryStream((int)archivo.Length);
        await flujo.CopyToAsync(memoria, cancelacion);
        var resultado = await subsanacion.SubirCorreccionAsync(
            UsuarioId, expedienteId, requisitoId, archivo.FileName, memoria.GetBuffer().AsMemory(0, (int)memoria.Length), cancelacion);
        return resultado.EsFallo
            ? RespuestasDeError.De(resultado.Error!)
            : Created($"/expedientes/{expedienteId}/adjuntos/{resultado.Valor.Id}/contenido", resultado.Valor);
    }

    /// <summary>Envío de la subsanación (T290, FR-215, FR-231): dentro del plazo, el expediente vuelve a revisión.</summary>
    [HttpPost("expedientes/{expedienteId:guid}/subsanar")]
    [Authorize(Policy = Politicas.AdministradoConCasilla)]
    public async Task<IActionResult> Subsanar(Guid expedienteId, [FromBody] SubsanarSolicitud? solicitud, CancellationToken cancelacion)
    {
        var resultado = await subsanacion.SubsanarAsync(UsuarioId, expedienteId, solicitud?.AdjuntoIds ?? [], solicitud?.Comentario, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(ExpedienteDelAdministradoRespuesta.De(resultado.Valor));
    }

    [HttpGet("expedientes/{expedienteId:guid}/constancias")]
    [Authorize(Policy = Politicas.AdministradoConCasilla)]
    public async Task<IActionResult> Constancias(Guid expedienteId, CancellationToken cancelacion)
    {
        var resultado = await expedientes.ConstanciasAsync(UsuarioId, expedienteId, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(new { constancias = resultado.Valor });
    }

    [HttpGet("constancias/{constanciaId:guid}")]
    [Authorize(Policy = Politicas.AdministradoConCasilla)]
    public async Task<IActionResult> Constancia(Guid constanciaId, CancellationToken cancelacion)
    {
        var resultado = await expedientes.ConstanciaAsync(UsuarioId, constanciaId, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(resultado.Valor);
    }

    /// <summary>
    /// Documento descifrado como descarga (FR-214): nunca se muestra en línea, no se guarda en caché y no se interpreta con otro tipo.
    /// Basta la sesión activa: el caso de uso decide si es del solicitante o del personal con acceso.
    /// </summary>
    [HttpGet("expedientes/{expedienteId:guid}/adjuntos/{adjuntoId:guid}/contenido")]
    [Authorize(Policy = Politicas.SesionActiva)]
    public async Task<IActionResult> Descargar(Guid expedienteId, Guid adjuntoId, CancellationToken cancelacion)
    {
        var roles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
        var resultado = await expedientes.DescargarAdjuntoAsync(
            UsuarioId, roles, expedienteId, adjuntoId, HttpContext.Connection.RemoteIpAddress?.ToString(), cancelacion);
        if (resultado.EsFallo)
        {
            return RespuestasDeError.De(resultado.Error!);
        }

        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        var documento = resultado.Valor;
        return File(documento.Contenido, documento.TipoDeContenido, documento.NombreDeArchivo);
    }
}
