using MesaPartes.Application.Pagos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Notificaciones;
using MesaPartes.Domain.Pagos;

namespace MesaPartes.Application.Expedientes;

/// <summary>
/// Expediente en la lista del administrado (esquema <c>ExpedienteResumen</c>); <paramref name="PagoEnCurso"/> si el último intento
/// de pago está pendiente con su orden vigente (T363, FR-278).
/// </summary>
public sealed record ExpedienteResumenVista(
    Guid Id, string Numero, string Tramite, string Estado, string? ParaBeneficiario, string Nota, DateTimeOffset ActualizadoEn, bool PagoEnCurso);

/// <summary>Un paso del avance que ve el administrado: <c>hecho</c>, <c>actual</c> o <c>pendiente</c>.</summary>
public sealed record PasoDeAvance(string Nombre, string Estado);

/// <summary>
/// Seguimiento para el administrado (esquema <c>ExpedienteDelAdministrado</c>): sin comentarios internos ni personal.
/// <paramref name="Observacion"/> solo mientras haya una observación pendiente (T288, FR-233).
/// </summary>
public sealed record ExpedienteDelAdministradoVista(
    ExpedienteResumenVista Resumen, DateTimeOffset PresentadoEn, DateTimeOffset? VenceEn, bool PlazoSuspendido, string Costo, bool DebePagar,
    IReadOnlyList<PasoDeAvance> Avance, ObservacionDelAdministradoVista? Observacion = null);

public sealed record PaginaDeMisExpedientes(IReadOnlyList<ExpedienteResumenVista> Expedientes, int Total);

/// <summary>
/// Constancia (esquema <c>Constancia</c>): sin datos personales; el código va en grupos de cuatro. <paramref name="ExpedienteId"/>
/// enlaza al seguimiento desde la pestaña Documentos (T366, FR-280). <paramref name="Pago"/> solo en la constancia de pago, con el
/// pago de su referencia (T369, FR-283). <paramref name="SurteEfectoEn"/> solo en la constancia de notificación, con la fecha de
/// efecto de su notificación (enmienda 20, FR-250).
/// </summary>
public sealed record ConstanciaVista(
    Guid Id, string Tipo, string NumeroExpediente, Guid ExpedienteId, DateTimeOffset EmitidaEn, string Institucion, string? Detalle, string Codigo,
    string Huella, PagoAprobadoVista? Pago = null, DateTimeOffset? SurteEfectoEn = null);

/// <summary>Una constancia con el expediente al que pertenece.</summary>
public sealed record ConstanciaDeExpediente(Constancia Constancia, Expediente Expediente);

/// <summary>Documento descifrado listo para descargar.</summary>
public sealed record DocumentoDescargado(byte[] Contenido, string TipoDeContenido, string NombreDeArchivo);

/// <summary>El entregable guardado de una respuesta notificada: el id de la notificación (dato asociado del cifrado) y su clave.</summary>
public sealed record EntregableDeRespuesta(Guid NotificacionId, string ClaveObjeto);

/// <summary>
/// Casos de uso del administrado sobre sus expedientes (FR-211, FR-214, FR-215, FR-233, FR-244). Un expediente de otro solicitante
/// o de otra institución es <c>no_encontrado</c>, sin revelar si existe.
/// </summary>
public interface IMisExpedientes
{
    /// <summary>Los expedientes del solicitante, del más reciente al más antiguo, de 20 en 20.</summary>
    Task<PaginaDeMisExpedientes> ListarAsync(Guid solicitanteId, int pagina, CancellationToken cancelacion);

    Task<Resultado<ExpedienteDelAdministradoVista>> ObtenerAsync(Guid solicitanteId, Guid expedienteId, CancellationToken cancelacion);

    Task<Resultado<IReadOnlyList<ConstanciaVista>>> ConstanciasAsync(Guid solicitanteId, Guid expedienteId, CancellationToken cancelacion);

    Task<Resultado<ConstanciaVista>> ConstanciaAsync(Guid solicitanteId, Guid constanciaId, CancellationToken cancelacion);

    /// <summary>
    /// Las constancias de todos los expedientes del solicitante, de la más reciente a la más antigua (pestaña Documentos, T366,
    /// FR-280). Su cantidad es el contador <c>documentos</c> de la casilla.
    /// </summary>
    Task<IReadOnlyList<ConstanciaVista>> MisConstanciasAsync(Guid solicitanteId, CancellationToken cancelacion);

    /// <summary>
    /// Descifra un documento del expediente para el solicitante o para el personal con acceso (mesa de partes y dirección; el
    /// acceso por bandeja del responsable de área llega con el corte 4). Cada descarga se audita.
    /// </summary>
    Task<Resultado<DocumentoDescargado>> DescargarAdjuntoAsync(
        Guid usuarioId, IReadOnlyCollection<string> roles, Guid expedienteId, Guid adjuntoId, string? direccionIp, CancellationToken cancelacion);
}

/// <summary>Puerto de lectura de los expedientes de la institución activa (filtro global y RLS).</summary>
public interface IRepositorioDeExpedientes
{
    Task<(IReadOnlyList<Expediente> Expedientes, int Total)> DelSolicitanteAsync(Guid solicitanteId, int saltar, int tomar, CancellationToken cancelacion);

    Task<Expediente?> ExpedienteAsync(Guid id, CancellationToken cancelacion);

    /// <summary>Beneficiarios (con nombres y DNI descifrados) de los expedientes indicados, por expediente.</summary>
    Task<IReadOnlyDictionary<Guid, BeneficiarioDeExpediente>> BeneficiariosAsync(IReadOnlyCollection<Guid> expedienteIds, CancellationToken cancelacion);

    /// <summary>Instante del último movimiento de cada expediente.</summary>
    Task<IReadOnlyDictionary<Guid, DateTimeOffset>> UltimosMovimientosAsync(IReadOnlyCollection<Guid> expedienteIds, CancellationToken cancelacion);

    /// <summary>De los expedientes indicados, los que tienen su último intento de pago vigente en <paramref name="ahora"/> (T363, FR-278).</summary>
    Task<IReadOnlySet<Guid>> ConPagoEnCursoAsync(IReadOnlyCollection<Guid> expedienteIds, DateTimeOffset ahora, CancellationToken cancelacion);

    Task<IReadOnlyList<Constancia>> ConstanciasAsync(Guid expedienteId, CancellationToken cancelacion);

    /// <summary>Las constancias de los expedientes del solicitante, cada una con su expediente (T366).</summary>
    Task<IReadOnlyList<ConstanciaDeExpediente>> ConstanciasDelSolicitanteAsync(Guid solicitanteId, CancellationToken cancelacion);

    Task<Constancia?> ConstanciaAsync(Guid id, CancellationToken cancelacion);

    /// <summary>Los pagos indicados de la institución activa, por identificador (para las constancias de pago, T369).</summary>
    Task<IReadOnlyDictionary<Guid, Pago>> PagosAsync(IReadOnlyCollection<Guid> pagoIds, CancellationToken cancelacion);

    Task<Adjunto?> AdjuntoAsync(Guid expedienteId, Guid adjuntoId, CancellationToken cancelacion);

    /// <summary>
    /// El documento de respuesta que se notificó en la casilla (el adjunto de la notificación de tipo <c>respuesta</c>); nulo si
    /// la respuesta todavía no se notificó (enmienda 23).
    /// </summary>
    Task<Guid?> DocumentoNotificadoAsync(Guid expedienteId, CancellationToken cancelacion);

    /// <summary>
    /// El PDF entregable de la respuesta notificada (T496, T497); nulo si no se notificó o se notificó antes de que existiera el
    /// entregable, caso en el que el titular recibe el documento original.
    /// </summary>
    Task<EntregableDeRespuesta?> EntregableNotificadoAsync(Guid expedienteId, CancellationToken cancelacion);

    /// <summary>La observación pendiente del expediente, con el motivo descifrado; nula si no hay (T288).</summary>
    Task<Observacion?> ObservacionPendienteAsync(Guid expedienteId, CancellationToken cancelacion);

    /// <summary>Cuándo surte efecto la notificación de la observación; nulo si no se notificó en la casilla (enmienda 20).</summary>
    Task<DateTimeOffset?> SurteEfectoDeLaObservacionAsync(Guid observacionId, CancellationToken cancelacion);

    /// <summary>Las notificaciones indicadas, por identificador (para las constancias de notificación, enmienda 20).</summary>
    Task<IReadOnlyDictionary<Guid, NotificacionDeCasilla>> NotificacionesAsync(IReadOnlyCollection<Guid> notificacionIds, CancellationToken cancelacion);

    Task<string> NombreDeInstitucionAsync(CancellationToken cancelacion);

    /// <summary>Guarda los eventos de auditoría de la unidad de trabajo.</summary>
    Task GuardarCambiosAsync(CancellationToken cancelacion);
}
