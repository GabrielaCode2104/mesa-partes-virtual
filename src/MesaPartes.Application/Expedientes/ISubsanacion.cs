using MesaPartes.Application.Presentacion;
using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Expedientes;

/// <summary>
/// Observación pendiente tal como la ve el administrado en su seguimiento (FR-233, esquema <c>ExpedienteDelAdministrado.observacion</c>):
/// el motivo, los requisitos observados por su texto, hasta cuándo puede subsanar y si ya venció ese plazo. Con la enmienda 20
/// (FR-294), cuándo surte efecto su notificación en la casilla; nulo en las observaciones anteriores a la enmienda.
/// </summary>
public sealed record ObservacionDelAdministradoVista(
    string Motivo, IReadOnlyList<string> Requisitos, DateTimeOffset SubsanarHasta, bool Vencida,
    IReadOnlyList<RequisitoObservadoVista>? RequisitosObservados = null, DateTimeOffset? SurteEfectoEn = null);

/// <summary>
/// Requisito observado con su clave (el identificador del requisito o <c>relacion_estudiante</c>). Con <c>NombreDocumento</c> pide un
/// documento corregido, que se sube con esa clave como <c>requisitoId</c> (enmienda 19, FR-292).
/// </summary>
public sealed record RequisitoObservadoVista(string Clave, string Texto, string? NombreDocumento);

/// <summary>
/// Subsanación del administrado (FR-215, FR-231, FR-243): sube los documentos corregidos a su expediente observado y, dentro del
/// plazo, lo envía de vuelta a revisión con el plazo reanudado. Un expediente de otro solicitante o de otra institución es
/// <c>no_encontrado</c>, sin revelar si existe.
/// </summary>
public interface ISubsanacion
{
    /// <summary>
    /// Guarda un documento corregido (PDF, JPEG o PNG, con el cupo del expediente) mientras haya una observación pendiente; sin ella
    /// responde <c>transicion_no_permitida</c>. Si la observación tiene requisitos que piden documento, <paramref name="requisitoId"/>
    /// es uno de ellos (enmienda 19, FR-292); si no tiene ninguno, se sube sin requisito. Otro caso responde <c>validacion</c>.
    /// </summary>
    Task<Resultado<AdjuntoVista>> SubirCorreccionAsync(
        Guid solicitanteId, Guid expedienteId, Guid? requisitoId, string? nombreOriginal, ReadOnlyMemory<byte> contenido,
        CancellationToken cancelacion);

    /// <summary>
    /// Subsana con los documentos corregidos subidos para la observación pendiente: el expediente vuelve a <c>en_revision</c> y el
    /// plazo se reanuda. Con el plazo de subsanación vencido responde <c>transicion_no_permitida</c>. El comentario opcional queda,
    /// cifrado, en el movimiento <c>subsanado</c> de la hoja de ruta (T391).
    /// </summary>
    Task<Resultado<ExpedienteDelAdministradoVista>> SubsanarAsync(
        Guid solicitanteId, Guid expedienteId, IReadOnlyList<Guid> adjuntoIds, string? comentario, CancellationToken cancelacion);
}
