using MesaPartes.Application.Tramites;
using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Presentacion;

/// <summary>Condición del solicitante cuando el trámite es para él mismo (FR-268): estudiante con su grado o exalumno con su año.</summary>
public sealed record CondicionPropia(string? Situacion, string? Grado, int? AnioEgreso);

/// <summary>Estudiante representado (esquema <c>PersonaBeneficiaria</c>, FR-269).</summary>
public sealed record PersonaBeneficiaria(string? Nombres, string? Dni, string? Situacion, string? Grado, int? AnioEgreso);

/// <summary>Datos del paso «¿Para quién es el trámite?» (esquema <c>CrearBorrador</c>).</summary>
public sealed record EntradaDeBorrador(
    Guid TramiteId, string? ParaQuien, CondicionPropia? CondicionPropia, PersonaBeneficiaria? Beneficiario, string? Relacion);

/// <summary>Documento adjunto tal como lo entrega la API (esquema <c>Adjunto</c>).</summary>
public sealed record AdjuntoVista(
    Guid Id, string Rol, Guid? RequisitoId, string Nombre, string TipoContenido, long TamanoBytes, string Sha256, DateTimeOffset SubidoEn,
    bool? Reemplazado = null);

/// <summary>Borrador con los requisitos que corresponden según la relación y los documentos subidos (esquema <c>Borrador</c>).</summary>
public sealed record BorradorVista(
    Guid Id, TramitePublicoVista Tramite, string ParaQuien, string Relacion, IReadOnlyList<RequisitoVista> Requisitos,
    IReadOnlyList<AdjuntoVista> Adjuntos, DateTimeOffset ExpiraEn);

/// <summary>Expediente recién presentado (esquema <c>ExpedientePresentado</c>).</summary>
public sealed record ExpedientePresentadoVista(Guid Id, string Numero, string Estado, string Costo, Guid ConstanciaId, bool DebePagar);

/// <summary>Resultado del envío; <see cref="YaExistia"/> si la clave de solicitud ya se había procesado (respuesta <c>200</c>).</summary>
public sealed record EnvioDeBorrador(ExpedientePresentadoVista Expediente, bool YaExistia);

/// <summary>
/// Casos de uso de la presentación del trámite (FR-207 a FR-214, FR-260, FR-261, FR-268 a FR-273). Todo es del solicitante de la
/// sesión dentro de la institución activa: un borrador ajeno, vencido o de otra institución es <c>no_encontrado</c>.
/// </summary>
public interface IPresentacion
{
    /// <summary>
    /// Paso «¿Para quién es el trámite?». Errores: <c>beneficiario_invalido</c>, <c>dni_igual_al_solicitante</c>,
    /// <c>tramite_no_disponible</c>, <c>horario_requerido</c> e <c>institucion_no_disponible</c>.
    /// </summary>
    Task<Resultado<BorradorVista>> CrearBorradorAsync(Guid solicitanteId, EntradaDeBorrador entrada, CancellationToken cancelacion);

    Task<Resultado<BorradorVista>> ObtenerBorradorAsync(Guid solicitanteId, Guid borradorId, CancellationToken cancelacion);

    /// <summary>
    /// Valida el documento por su firma de bytes y los límites del expediente, lo guarda cifrado y lo agrega al borrador. Errores:
    /// <c>archivo_no_permitido</c>, <c>archivo_demasiado_grande</c>, <c>limite_de_archivos</c> y <c>validacion</c> si el requisito no
    /// corresponde o no es de adjuntar.
    /// </summary>
    Task<Resultado<AdjuntoVista>> SubirAdjuntoAsync(
        Guid solicitanteId, Guid borradorId, Guid? requisitoId, string? nombreOriginal, ReadOnlyMemory<byte> contenido, CancellationToken cancelacion);

    Task<Resultado> QuitarAdjuntoAsync(Guid solicitanteId, Guid borradorId, Guid adjuntoId, CancellationToken cancelacion);

    /// <summary>
    /// Declara y presenta en una sola transacción: número del contador, expediente, beneficiario, adjuntos, movimiento y constancia;
    /// un solo expediente por clave de solicitud. Errores: <c>declaracion_requerida</c>, <c>requisito_faltante</c>,
    /// <c>tramite_no_disponible</c>, <c>horario_requerido</c> e <c>institucion_no_disponible</c>.
    /// </summary>
    Task<Resultado<EnvioDeBorrador>> EnviarAsync(
        Guid solicitanteId, Guid borradorId, Guid claveSolicitud, bool declaracionDeVeracidad, string? direccionIp, CancellationToken cancelacion);
}

/// <summary>Plantillas de la bandeja de salida que usa la presentación; las renderiza Infrastructure.</summary>
public static class PlantillasDeLaPresentacion
{
    /// <summary>Correo al solicitante con el número y el trámite; parámetros <c>numero</c>, <c>tramite</c> e <c>institucion</c>.</summary>
    public const string ExpedientePresentado = "expediente_presentado";
}
