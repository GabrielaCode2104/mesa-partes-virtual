using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Gestion;
using MesaPartes.Domain.Compartido;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Gestión de expedientes por el personal (T290; FR-229 a FR-240): bandejas por rol, el expediente con su hoja de ruta y los
/// movimientos del corte 4. Solo mesa de partes, responsables de área y dirección; la persona actúa con el rol de su sesión. Los
/// errores llegan del caso de uso con su código: <c>transicion_no_permitida</c> y <c>conflicto_de_estado</c> son <c>409</c>,
/// <c>expediente_propio</c> y <c>sin_permiso</c> son <c>403</c> y un expediente que no existe en la institución es <c>404</c>.
/// </summary>
[ApiController]
[Route("gestion")]
[Authorize(Policy = Politicas.PersonalDeGestion)]
public sealed class GestionController(IGestion gestion) : ControllerBase
{
    /// <summary>Límite del cuerpo de la subida: un archivo de 5 MB más el margen del multipart; lo demás lo decide el caso de uso.</summary>
    private const long LimiteDeLaSubida = 6 * 1024 * 1024;

    private static readonly ErrorDeDominio SinVersion = ErrorDeDominio.Validacion(
        "validacion", "Falta la versión del expediente que vio. Vuelva a abrirlo e inténtelo de nuevo.");

    private Guid UsuarioId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private string Rol => User.FindFirstValue(ClaimTypes.Role)!;

    [HttpGet("bandeja")]
    public async Task<IActionResult> Bandeja([FromQuery] string? vista, [FromQuery] int? pagina, CancellationToken cancelacion)
        => Responder(await gestion.BandejaAsync(UsuarioId, Rol, vista, Math.Max(pagina ?? 1, 1), cancelacion));

    /// <summary>Áreas activas para elegir el destino de una derivación (T392, enmienda 14, FR-236).</summary>
    [HttpGet("areas")]
    public async Task<IActionResult> Areas(CancellationToken cancelacion)
    {
        var resultado = await gestion.AreasAsync(UsuarioId, Rol, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(new { areas = resultado.Valor });
    }

    [HttpGet("expedientes/{expedienteId:guid}")]
    public async Task<IActionResult> Obtener(Guid expedienteId, CancellationToken cancelacion)
        => Responder(await gestion.ObtenerAsync(UsuarioId, Rol, expedienteId, cancelacion));

    /// <summary>
    /// Documento del legajo descifrado como descarga (enmienda 32, FR-308, FR-310, T485): nunca se muestra en línea ni se guarda en
    /// caché. Lo abre quien ve el legajo; sin acceso es <c>403</c> y un documento que no existe en la institución, <c>404</c>.
    /// </summary>
    [HttpGet("expedientes/{expedienteId:guid}/documentos/{documentoId:guid}/contenido")]
    public async Task<IActionResult> AbrirDocumento(Guid expedienteId, Guid documentoId, CancellationToken cancelacion)
    {
        var resultado = await gestion.AbrirDocumentoDelLegajoAsync(
            UsuarioId, Rol, expedienteId, documentoId, HttpContext.Connection.RemoteIpAddress?.ToString(), cancelacion);
        if (resultado.EsFallo)
        {
            return RespuestasDeError.De(resultado.Error!);
        }

        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        var documento = resultado.Valor;
        return File(documento.Contenido, documento.TipoDeContenido, documento.NombreDeArchivo);
    }

    [HttpPost("expedientes/{expedienteId:guid}/verificar-y-derivar")]
    public async Task<IActionResult> VerificarYDerivar(Guid expedienteId, [FromBody] VerificarYDerivarSolicitud solicitud, CancellationToken cancelacion)
    {
        if (solicitud?.VersionEsperada is not { } version)
        {
            return RespuestasDeError.De(SinVersion);
        }

        var entrada = new EntradaVerificarYDerivar(
            version, solicitud.Verificaciones ?? [], solicitud.Destino?.AreaId, solicitud.Destino?.PersonaId, solicitud.Indicacion, solicitud.MotivoDesvio);
        return Responder(await gestion.VerificarYDerivarAsync(UsuarioId, Rol, expedienteId, entrada, cancelacion));
    }

    /// <summary>Visto bueno de la oficina que tiene el expediente y derivación al siguiente paso (enmienda 32, FR-313, T491).</summary>
    [HttpPost("expedientes/{expedienteId:guid}/dar-visto-bueno-y-derivar")]
    public async Task<IActionResult> DarVistoBuenoYDerivar(
        Guid expedienteId, [FromBody] VistoBuenoYDerivarSolicitud solicitud, CancellationToken cancelacion)
        => solicitud?.VersionEsperada is not { } version
            ? RespuestasDeError.De(SinVersion)
            : Responder(await gestion.DarVistoBuenoYDerivarAsync(
                UsuarioId, Rol, expedienteId, new EntradaVistoBuenoYDerivar(version, solicitud.AreaDestinoId, solicitud.MotivoDesvio), cancelacion));

    [HttpPost("expedientes/{expedienteId:guid}/observar")]
    public async Task<IActionResult> Observar(Guid expedienteId, [FromBody] ObservarSolicitud solicitud, CancellationToken cancelacion)
        => solicitud?.VersionEsperada is not { } version
            ? RespuestasDeError.De(SinVersion)
            : Responder(await gestion.ObservarAsync(
                UsuarioId, Rol, expedienteId, new EntradaObservar(version, solicitud.Motivo, solicitud.RequisitosObservados ?? []), cancelacion));

    [HttpPost("expedientes/{expedienteId:guid}/tomar")]
    public async Task<IActionResult> Tomar(Guid expedienteId, [FromBody] ConVersionSolicitud solicitud, CancellationToken cancelacion)
        => solicitud?.VersionEsperada is not { } version
            ? RespuestasDeError.De(SinVersion)
            : Responder(await gestion.TomarAsync(UsuarioId, Rol, expedienteId, version, cancelacion));

    [HttpPost("expedientes/{expedienteId:guid}/respuesta")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(LimiteDeLaSubida)]
    public async Task<IActionResult> AdjuntarRespuesta(
        Guid expedienteId, IFormFile? archivo, [FromForm] int? versionEsperada, CancellationToken cancelacion)
    {
        if (archivo is null || archivo.Length == 0)
        {
            return RespuestasDeError.De(ErrorDeDominio.Validacion("validacion", "Elija el documento de respuesta en PDF."));
        }

        await using var flujo = archivo.OpenReadStream();
        using var memoria = new MemoryStream((int)archivo.Length);
        await flujo.CopyToAsync(memoria, cancelacion);
        var resultado = await gestion.AdjuntarRespuestaAsync(
            UsuarioId, Rol, expedienteId, archivo.FileName, memoria.GetBuffer().AsMemory(0, (int)memoria.Length), versionEsperada, cancelacion);
        return resultado.EsFallo
            ? RespuestasDeError.De(resultado.Error!)
            : Created($"/expedientes/{expedienteId}/adjuntos/{resultado.Valor.Id}/contenido", resultado.Valor);
    }

    /// <summary>Documento complementario interno de la oficina que tiene el expediente (enmienda 32, FR-311, T488).</summary>
    [HttpPost("expedientes/{expedienteId:guid}/documentos-internos")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(LimiteDeLaSubida)]
    public async Task<IActionResult> AdjuntarDocumentoInterno(
        Guid expedienteId, IFormFile? archivo, [FromForm] int? versionEsperada, CancellationToken cancelacion)
    {
        if (archivo is null || archivo.Length == 0)
        {
            return RespuestasDeError.De(ErrorDeDominio.Validacion("validacion", "Elija el documento en PDF, JPG o PNG."));
        }

        await using var flujo = archivo.OpenReadStream();
        using var memoria = new MemoryStream((int)archivo.Length);
        await flujo.CopyToAsync(memoria, cancelacion);
        var resultado = await gestion.AdjuntarDocumentoInternoAsync(
            UsuarioId, Rol, expedienteId, archivo.FileName, memoria.GetBuffer().AsMemory(0, (int)memoria.Length), versionEsperada, cancelacion);
        return resultado.EsFallo
            ? RespuestasDeError.De(resultado.Error!)
            : Created($"/gestion/expedientes/{expedienteId}/documentos/{resultado.Valor.Id}/contenido", resultado.Valor);
    }

    [HttpPost("expedientes/{expedienteId:guid}/enviar-a-aprobacion")]
    public async Task<IActionResult> EnviarAAprobacion(Guid expedienteId, [FromBody] ConVersionSolicitud solicitud, CancellationToken cancelacion)
        => solicitud?.VersionEsperada is not { } version
            ? RespuestasDeError.De(SinVersion)
            : Responder(await gestion.EnviarAAprobacionAsync(UsuarioId, Rol, expedienteId, version, cancelacion));

    [HttpPost("expedientes/{expedienteId:guid}/devolver")]
    public async Task<IActionResult> Devolver(Guid expedienteId, [FromBody] ConMotivoSolicitud solicitud, CancellationToken cancelacion)
        => solicitud?.VersionEsperada is not { } version
            ? RespuestasDeError.De(SinVersion)
            : Responder(await gestion.DevolverAsync(UsuarioId, Rol, expedienteId, new EntradaConMotivo(version, solicitud.Motivo, solicitud.Tipo), cancelacion));

    /// <summary>
    /// Aprobar o denegar y firmar (T304; FR-246, FR-247): solo el director (<c>403 sin_permiso</c>), nunca sobre su propio expediente
    /// (<c>403 expediente_propio</c>); sin documento de respuesta o sin motivo al denegar, <c>422</c>.
    /// </summary>
    [HttpPost("expedientes/{expedienteId:guid}/resolver")]
    public async Task<IActionResult> Resolver(Guid expedienteId, [FromBody] ResolverSolicitud solicitud, CancellationToken cancelacion)
        => solicitud?.VersionEsperada is not { } version
            ? RespuestasDeError.De(SinVersion)
            : Responder(await gestion.ResolverAsync(
                UsuarioId, Rol, expedienteId, new EntradaResolver(version, solicitud.Resultado, solicitud.Motivo), cancelacion));

    /// <summary>
    /// Notificar la respuesta firmada en la casilla del solicitante (T445; enmienda 23, FR-248 a FR-250, FR-303, FR-304): mesa de
    /// partes o el responsable del área actual (<c>403 sin_permiso</c>), nunca sobre su propio expediente (<c>403
    /// expediente_propio</c>); si el documento cambió después de la firma, <c>409 documento_alterado</c>; si otra solicitud notificó
    /// antes, <c>409 conflicto_de_estado</c>.
    /// </summary>
    [HttpPost("expedientes/{expedienteId:guid}/notificar")]
    public async Task<IActionResult> Notificar(Guid expedienteId, [FromBody] ConVersionSolicitud solicitud, CancellationToken cancelacion)
        => solicitud?.VersionEsperada is not { } version
            ? RespuestasDeError.De(SinVersion)
            : Responder(await gestion.NotificarAsync(UsuarioId, Rol, expedienteId, version, cancelacion));

    /// <summary>
    /// Archivar un observado con la subsanación vencida o, desde la enmienda 23 (FR-303), un notificado: mesa de partes, o el
    /// responsable de área o el director del área actual. Motivo obligatorio.
    /// </summary>
    [HttpPost("expedientes/{expedienteId:guid}/archivar")]
    public async Task<IActionResult> Archivar(Guid expedienteId, [FromBody] ConMotivoSolicitud solicitud, CancellationToken cancelacion)
        => solicitud?.VersionEsperada is not { } version
            ? RespuestasDeError.De(SinVersion)
            : Responder(await gestion.ArchivarAsync(UsuarioId, Rol, expedienteId, new EntradaConMotivo(version, solicitud.Motivo), cancelacion));

    private IActionResult Responder<T>(Resultado<T> resultado)
        => resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(resultado.Valor);
}
