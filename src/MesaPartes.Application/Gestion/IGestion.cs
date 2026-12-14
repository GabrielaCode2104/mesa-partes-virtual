using MesaPartes.Application.Expedientes;
using MesaPartes.Application.Presentacion;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Expedientes;

namespace MesaPartes.Application.Gestion;

/// <summary>Entrada de <c>verificarYDerivar</c> (esquema <c>VerificarYDerivar</c>).</summary>
public sealed record EntradaVerificarYDerivar(
    int VersionEsperada, IReadOnlyList<FilaDeVerificacion> Verificaciones, Guid? AreaId, Guid? PersonaId, string? Indicacion,
    string? MotivoDesvio);

/// <summary>Entrada de <c>observarExpediente</c> (esquema <c>Observar</c>).</summary>
public sealed record EntradaObservar(int VersionEsperada, string? Motivo, IReadOnlyList<string> RequisitosObservados);

/// <summary>Entrada de <c>devolverExpediente</c> y <c>archivarExpediente</c> (esquema <c>ConMotivo</c>).</summary>
public sealed record EntradaConMotivo(int VersionEsperada, string? Motivo, string? Tipo = null);

/// <summary>
/// Cuerpo de <c>dar-visto-bueno-y-derivar</c> (enmienda 32, FR-313): sin <see cref="AreaDestinoId"/> deriva al siguiente paso de la
/// ruta; con otro destino es un desvío y exige <see cref="MotivoDesvio"/>.
/// </summary>
public sealed record EntradaVistoBuenoYDerivar(int VersionEsperada, Guid? AreaDestinoId, string? MotivoDesvio);

/// <summary>Entrada de <c>resolverExpediente</c> (esquema <c>Resolver</c>): <c>aprobado</c> o <c>denegado</c>, y el motivo al denegar.</summary>
public sealed record EntradaResolver(int VersionEsperada, string? Resultado, string? Motivo);

/// <summary>
/// Firma vigente del expediente para el personal (esquema <c>ExpedienteDeGestion.firma</c>, FR-246, FR-305): quién y cuándo, el
/// resultado, la huella firmada y la recalculada ahora sobre el documento guardado. <c>Sha256Actual</c> es nulo si el documento ya
/// no está en el almacén, y entonces tampoco está íntegro.
/// </summary>
public sealed record FirmaDeGestionVista(
    string Firmante, DateTimeOffset FirmadoEn, string Resultado, string Sha256, bool DocumentoIntegro, string? Sha256Actual,
    EtiquetaDeFirmaVista? Etiqueta = null);

/// <summary>Elemento de una bandeja (esquema <c>BandejaElemento</c>); el beneficiario va con el DNI parcialmente oculto.</summary>
public sealed record ElementoDeBandejaVista(
    Guid Id, string Numero, string Tramite, string Estado, DateTimeOffset PresentadoEn, DateTimeOffset? VenceEn,
    DateTimeOffset? SubsanarHasta, bool SubsanacionVencida, bool PorVencer, bool Vencido, string? Indicacion, string? Beneficiario,
    int Version, string? AreaActual = null);

/// <summary>Conteos de la cabecera de la bandeja.</summary>
public sealed record ResumenDeBandejaVista(int EnRevision, int PorVencer, int Vencidos, int Observados);

/// <summary>Página de una bandeja (esquema <c>BandejaPagina</c>).</summary>
public sealed record BandejaVista(IReadOnlyList<ElementoDeBandejaVista> Elementos, int Total, int Pagina, ResumenDeBandejaVista? Resumen);

/// <summary>Solicitante con el DNI parcialmente oculto (<c>4•••••78</c>).</summary>
public sealed record PersonaDeGestionVista(string Nombres, string DniOculto);

/// <summary>Beneficiario con el DNI parcialmente oculto, su situación y su relación con el solicitante.</summary>
public sealed record BeneficiarioDeGestionVista(string Nombres, string DniOculto, string Situacion, string? GradoOAnioEgreso, string Relacion);

/// <summary>
/// Área activa de la institución que se puede elegir como destino de una derivación (T392, enmienda 14, FR-236). <c>Atendida</c>
/// dice si alguien con perfil activo de responsable de área o de director la atiende (enmienda 19, FR-293).
/// </summary>
public sealed record AreaDeGestionVista(Guid Id, string Nombre, bool Atendida = false);

/// <summary>
/// Paso de la ruta sugerida: <c>hecho</c>, <c>actual</c> o <c>pendiente</c>. El área va con su identificador para saber si el
/// destino elegido es un desvío (T392, enmienda 14).
/// </summary>
public sealed record PasoDeRutaVista(Guid AreaId, string Area, string Accion, string Estado);

/// <summary>Fila que mesa de partes debe verificar; la relación con el estudiante solo en representaciones.</summary>
public sealed record RequisitoAVerificarVista(string Clave, string Texto, string? NombreDocumento);

/// <summary>Movimiento de la hoja de ruta para el personal (esquema <c>Movimiento</c>).</summary>
public sealed record MovimientoDeGestionVista(
    int Secuencia, string Accion, DateTimeOffset CreadoEn, string Actor, string? Desde, string? Hacia, string? EstadoAnterior,
    string EstadoNuevo, string? Comentario, bool EsDesvio, IReadOnlyList<string>? RequisitosObservados = null,
    IReadOnlyList<Guid>? Adjuntos = null);

/// <summary>
/// A dónde irán los avisos y cuándo surtiría efecto la notificación si se hiciera ahora (esquema
/// <c>ExpedienteDeGestion.notificacionPrevista</c>, enmienda 23, FR-250, FR-305). El celular es nulo si el solicitante no lo tiene.
/// </summary>
public sealed record NotificacionPrevistaVista(string CorreoOculto, string? CelularOculto, DateTimeOffset SurteEfectoEn, bool DentroDelHorario);

/// <summary>
/// La respuesta ya notificada (esquema <c>ExpedienteDeGestion.notificacion</c>, enmienda 23, FR-305, FR-306): el depósito, la fecha
/// de efecto, la constancia, la primera lectura, el plazo para confirmar y el estado de cada aviso. El SMS es nulo sin celular.
/// </summary>
public sealed record NotificacionDeGestionVista(
    DateTimeOffset DepositadaEn, DateTimeOffset SurteEfectoEn, Guid ConstanciaId, string CodigoConstancia, DateTimeOffset? PrimeraLecturaEn,
    DateTimeOffset? PlazoConfirmacionHasta, string AvisoCorreo, string? AvisoSms);

/// <summary>Expediente con su hoja de ruta completa para el personal (esquema <c>ExpedienteDeGestion</c>, FR-230, FR-233, FR-235).</summary>
public sealed record ExpedienteDeGestionVista(
    Guid Id, string Numero, string Tramite, string Estado, int Version, PersonaDeGestionVista Solicitante,
    BeneficiarioDeGestionVista Beneficiario, DateTimeOffset PresentadoEn, DateTimeOffset? VenceEn, bool PlazoSuspendido,
    int? DiasHabilesRestantes, IReadOnlyList<PasoDeRutaVista> Ruta, IReadOnlyList<RequisitoAVerificarVista> RequisitosAVerificar,
    IReadOnlyList<MovimientoDeGestionVista> Movimientos, IReadOnlyList<AdjuntoVista> Adjuntos, IReadOnlyList<string> AccionesPermitidas,
    ObservacionDelAdministradoVista? Observacion = null, int PlazoSubsanacionDias = 0, FirmaDeGestionVista? Firma = null,
    NotificacionPrevistaVista? NotificacionPrevista = null, NotificacionDeGestionVista? Notificacion = null, LegajoVista? Legajo = null);

/// <summary>
/// Los documentos del expediente agrupados por tipo (enmienda 32, FR-308, FR-309): del administrado, internos de las oficinas y el
/// documento resultado vigente. Solo lo trae quien ve el legajo (<see cref="AccesoAlLegajo"/>).
/// </summary>
public sealed record LegajoVista(
    IReadOnlyList<Presentacion.AdjuntoVista> DocumentosDelAdministrado, IReadOnlyList<Presentacion.AdjuntoVista> DocumentosInternos,
    Presentacion.AdjuntoVista? DocumentoResultado);

/// <summary>Plantillas de mensajes de la gestión de expedientes.</summary>
public static class PlantillasDeGestion
{
    /// <summary>Aviso al solicitante de que su expediente fue observado (FR-231), sin el motivo: lo ve en su casilla.</summary>
    public const string ExpedienteObservado = "expediente_observado";

    /// <summary>
    /// Aviso al solicitante de que la respuesta está en su casilla (enmienda 23, FR-249, FR-305): el número y cuándo surte efecto,
    /// sin el resultado, el motivo ni nombres.
    /// </summary>
    public const string RespuestaNotificada = "respuesta_notificada";
}

/// <summary>
/// Casos de uso del personal sobre los expedientes (FR-229 a FR-240, FR-263, FR-266): bandejas por rol y área, el expediente
/// con su hoja de ruta y los movimientos del corte 4. La persona se identifica por su cuenta y el rol de su sesión.
/// </summary>
public interface IGestion
{
    Task<Resultado<BandejaVista>> BandejaAsync(Guid usuarioId, string rol, string? vista, int pagina, CancellationToken cancelacion);

    /// <summary>Las áreas activas de la institución para elegir el destino de una derivación; <c>sin_permiso</c> si no es del personal de gestión.</summary>
    Task<Resultado<IReadOnlyList<AreaDeGestionVista>>> AreasAsync(Guid usuarioId, string rol, CancellationToken cancelacion);

    Task<Resultado<ExpedienteDeGestionVista>> ObtenerAsync(Guid usuarioId, string rol, Guid expedienteId, CancellationToken cancelacion);

    /// <summary>
    /// Abre un documento del legajo del expediente (enmienda 32, FR-308, FR-310): del administrado, interno o resultado. Responde
    /// <c>sin_permiso</c> si la persona no ve el legajo y <c>no_encontrado</c> si el documento no existe en la institución.
    /// </summary>
    Task<Resultado<Expedientes.DocumentoDescargado>> AbrirDocumentoDelLegajoAsync(
        Guid usuarioId, string rol, Guid expedienteId, Guid documentoId, string? direccionIp, CancellationToken cancelacion);

    Task<Resultado<ExpedienteDeGestionVista>> VerificarYDerivarAsync(
        Guid usuarioId, string rol, Guid expedienteId, EntradaVerificarYDerivar entrada, CancellationToken cancelacion);

    Task<Resultado<ExpedienteDeGestionVista>> ObservarAsync(
        Guid usuarioId, string rol, Guid expedienteId, EntradaObservar entrada, CancellationToken cancelacion);

    Task<Resultado<ExpedienteDeGestionVista>> TomarAsync(
        Guid usuarioId, string rol, Guid expedienteId, int versionEsperada, CancellationToken cancelacion);

    Task<Resultado<ExpedienteDeGestionVista>> DevolverAsync(
        Guid usuarioId, string rol, Guid expedienteId, EntradaConMotivo entrada, CancellationToken cancelacion);

    Task<Resultado<AdjuntoVista>> AdjuntarRespuestaAsync(
        Guid usuarioId, string rol, Guid expedienteId, string? nombreOriginal, ReadOnlyMemory<byte> contenido, int? versionEsperada,
        CancellationToken cancelacion);

    /// <summary>
    /// Adjunta un documento complementario interno (enmienda 32, FR-309, FR-311): la oficina que tiene el expediente, con su cupo
    /// propio de 10 archivos y 20 MB. No se entrega al administrado.
    /// </summary>
    Task<Resultado<AdjuntoVista>> AdjuntarDocumentoInternoAsync(
        Guid usuarioId, string rol, Guid expedienteId, string? nombreOriginal, ReadOnlyMemory<byte> contenido, int? versionEsperada,
        CancellationToken cancelacion);

    /// <summary>
    /// Da el visto bueno de la oficina que tomó el expediente y lo deriva al siguiente paso en la misma operación (enmienda 32, FR-313).
    /// </summary>
    Task<Resultado<ExpedienteDeGestionVista>> DarVistoBuenoYDerivarAsync(
        Guid usuarioId, string rol, Guid expedienteId, EntradaVistoBuenoYDerivar entrada, CancellationToken cancelacion);

    Task<Resultado<ExpedienteDeGestionVista>> EnviarAAprobacionAsync(
        Guid usuarioId, string rol, Guid expedienteId, int versionEsperada, CancellationToken cancelacion);

    Task<Resultado<ExpedienteDeGestionVista>> ArchivarAsync(
        Guid usuarioId, string rol, Guid expedienteId, EntradaConMotivo entrada, CancellationToken cancelacion);

    /// <summary>El director aprueba o deniega y firma el documento de respuesta vigente (FR-246, FR-302).</summary>
    Task<Resultado<ExpedienteDeGestionVista>> ResolverAsync(
        Guid usuarioId, string rol, Guid expedienteId, EntradaResolver entrada, CancellationToken cancelacion);

    /// <summary>
    /// Notifica la respuesta firmada en la casilla del solicitante (enmienda 23, FR-248 a FR-250, FR-303, FR-304): mesa de partes o
    /// el responsable del área actual, con la huella del documento comprobada antes de notificar.
    /// </summary>
    Task<Resultado<ExpedienteDeGestionVista>> NotificarAsync(
        Guid usuarioId, string rol, Guid expedienteId, int versionEsperada, CancellationToken cancelacion);
}
