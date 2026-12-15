using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Firmas;
using MesaPartes.Domain.Notificaciones;

namespace MesaPartes.Application.Gestion;

/// <summary>
/// Expediente con lo que la gestión necesita y el expediente no guarda: los índices ciegos del DNI del solicitante y del
/// beneficiario (regla del propio expediente, FR-240), la relación declarada (lista de verificación, FR-266) y el correo del
/// solicitante (aviso de observación). Con la enmienda 20 (FR-294), la casilla del solicitante en la institución, donde se deposita
/// la observación, y su celular, al que va el SMS; los dos son nulos si el solicitante no los tiene.
/// </summary>
public sealed record ExpedienteParaGestion(
    Expediente Expediente, string? SolicitanteDniIdx, string? BeneficiarioDniIdx, string Relacion, string? CorreoDelSolicitante,
    Guid? CasillaDelSolicitante = null, string? CelularDelSolicitante = null);

/// <summary>
/// Qué expedientes lista una bandeja: los estados de la vista, el área (nula si no se filtra por área) y la persona, cuyos
/// expedientes propios (como solicitante o beneficiaria) no aparecen (FR-240).
/// </summary>
public sealed record FiltroDeBandeja(string Vista, IReadOnlyList<string> Estados, Guid? AreaId, Guid ActorId, string? ActorDniIdx);

/// <summary>La última firma del expediente, con el nombre y el rol de quien firmó y el documento firmado (FR-246, FR-305).</summary>
public sealed record FirmaVigente(Firma Firma, string Firmante, Adjunto Documento);

/// <summary>
/// La notificación de la respuesta del expediente con su constancia de notificación y el estado de los mensajes de sus avisos
/// (enmienda 23, FR-305, FR-306). El mensaje es nulo si la notificación no tiene ese aviso.
/// </summary>
public sealed record NotificacionDeRespuesta(
    NotificacionDeCasilla Notificacion, Constancia Constancia, Notificaciones.EstadoDeMensaje? Correo, Notificaciones.EstadoDeMensaje? Sms);

/// <summary>Archivos y bytes que ya tiene un expediente (FR-209).</summary>
public sealed record CupoDeAdjuntos(int Archivos, long Bytes);

/// <summary>
/// Persistencia de la gestión en la institución activa (filtro global y RLS). <see cref="GuardarCambiosAsync"/> aplica el control
/// optimista por versión (R-207): si otra solicitud cambió el expediente, no guarda nada, descarta la unidad de trabajo y
/// devuelve falso.
/// </summary>
public interface IRepositorioDeGestion
{
    /// <summary>La persona del personal activa en la institución con ese rol, con su área y el índice de su DNI; nula si no lo es.</summary>
    Task<ActorDeGestion?> ActorAsync(Guid usuarioId, string rol, CancellationToken cancelacion);

    /// <summary>
    /// Nombre, cargo y área con que figura quien actúa («Rosa Pérez», «Responsable de área», «Secretaría académica»), para el visto
    /// bueno y la firma (enmiendas 32 y T495, FR-313, FR-326). El director lleva el cargo «Director».
    /// </summary>
    Task<IdentidadDelPersonal> IdentidadAsync(Guid usuarioId, string rol, Guid? areaId, CancellationToken cancelacion);

    /// <summary>El expediente con seguimiento de cambios y sus datos para la gestión; nulo si no existe en la institución.</summary>
    Task<ExpedienteParaGestion?> ExpedienteAsync(Guid expedienteId, CancellationToken cancelacion);

    /// <summary>La hoja de ruta del expediente en orden de secuencia.</summary>
    Task<IReadOnlyList<Movimiento>> HojaDeRutaAsync(Guid expedienteId, CancellationToken cancelacion);

    /// <summary>La observación pendiente del expediente, con seguimiento de cambios; nula si no hay.</summary>
    Task<Observacion?> ObservacionPendienteAsync(Guid expedienteId, CancellationToken cancelacion);

    Task<bool> TieneDocumentoDeRespuestaAsync(Guid expedienteId, CancellationToken cancelacion);

    Task<CupoDeAdjuntos> CupoDelExpedienteAsync(Guid expedienteId, CancellationToken cancelacion);

    /// <summary>Los documentos internos que ya tiene el expediente, que tienen su propio cupo (enmienda 32, FR-311).</summary>
    Task<CupoDeAdjuntos> CupoDeInternosAsync(Guid expedienteId, CancellationToken cancelacion);

    /// <summary>De los adjuntos indicados, los que pertenecen al expediente (T288); los ajenos no aparecen.</summary>
    Task<IReadOnlyList<Adjunto>> AdjuntosDelExpedienteAsync(Guid expedienteId, IReadOnlyCollection<Guid> adjuntoIds, CancellationToken cancelacion);

    Task<int> SiguienteSecuenciaAsync(Guid expedienteId, CancellationToken cancelacion);

    /// <summary>Días hábiles para subsanar de la institución (<c>configuracion_tramites</c>, 2 por defecto).</summary>
    Task<int> PlazoSubsanacionDiasAsync(CancellationToken cancelacion);

    void Agregar(Movimiento movimiento);

    void Agregar(VerificacionDeRequisito verificacion);

    void Agregar(Observacion observacion);

    void Agregar(Adjunto adjunto);

    /// <summary>La notificación de la observación en la casilla del solicitante (enmienda 20, FR-294).</summary>
    void Agregar(NotificacionDeCasilla notificacion);

    /// <summary>La constancia de notificación (enmienda 20, FR-244).</summary>
    void Agregar(Constancia constancia);

    /// <summary>La firma electrónica simple que deja resolver (FR-246).</summary>
    void Agregar(Firma firma);

    /// <summary>El documento de respuesta vigente: el último adjunto de respuesta del expediente; nulo si no hay.</summary>
    Task<Adjunto?> DocumentoDeRespuestaVigenteAsync(Guid expedienteId, CancellationToken cancelacion);

    /// <summary>La última firma del expediente; nula si nunca se firmó.</summary>
    Task<FirmaVigente?> FirmaVigenteAsync(Guid expedienteId, CancellationToken cancelacion);

    /// <summary>El nombre de la institución activa, para el encabezado de la página del sello del entregable (T516, FR-327).</summary>
    Task<string> NombreDeLaInstitucionAsync(CancellationToken cancelacion);

    /// <summary>Cuándo surte efecto la notificación de la observación; nulo si no se notificó en la casilla (enmienda 20).</summary>
    Task<DateTimeOffset?> SurteEfectoDeLaObservacionAsync(Guid observacionId, CancellationToken cancelacion);

    /// <summary>La notificación de la respuesta del expediente con su constancia y sus avisos; nula si no se notificó (enmienda 23).</summary>
    Task<NotificacionDeRespuesta?> NotificacionDeRespuestaAsync(Guid expedienteId, CancellationToken cancelacion);

    /// <summary>Guarda la unidad de trabajo; falso si otra solicitud cambió el expediente antes (no se guarda nada).</summary>
    Task<bool> GuardarCambiosAsync(CancellationToken cancelacion);

    /// <summary>Una página de la bandeja ordenada por vencimiento, con los nombres descifrados solo para esa página.</summary>
    Task<BandejaVista> BandejaAsync(FiltroDeBandeja filtro, int pagina, DateTimeOffset ahora, CancellationToken cancelacion);

    /// <summary>Las áreas activas de la institución activa, ordenadas por nombre (T392).</summary>
    Task<IReadOnlyList<AreaDeGestionVista>> AreasActivasAsync(CancellationToken cancelacion);

    /// <summary>
    /// Las áreas de la institución activa que alguien atiende: con un perfil activo de responsable de área o de director con esa
    /// área, de una cuenta activa (enmienda 19, FR-293).
    /// </summary>
    Task<IReadOnlySet<Guid>> AreasAtendidasAsync(CancellationToken cancelacion);

    /// <summary>Todas las observaciones del expediente, en el orden en que se abrieron (enmienda 19, FR-292).</summary>
    Task<IReadOnlyList<Observacion>> ObservacionesAsync(Guid expedienteId, CancellationToken cancelacion);

    /// <summary>La vista del expediente para el personal, sin las acciones permitidas (las calcula Application); nula si no existe.</summary>
    Task<ExpedienteDeGestionVista?> VistaAsync(Guid expedienteId, CancellationToken cancelacion);
}
