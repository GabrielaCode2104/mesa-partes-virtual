using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Expedientes;

/// <summary>Estados de una observación (data-model.md <c>observaciones.estado</c>); «vencida» se deriva al leer.</summary>
public static class EstadoDeObservacion
{
    public const string Pendiente = "pendiente";
    public const string Subsanada = "subsanada";
    public const string Vencida = "vencida";
}

/// <summary>
/// Observación de mesa de partes (FR-231, FR-263; data-model.md <c>observaciones.*</c>): motivo, requisitos observados y plazo
/// de subsanación. Nace pendiente al observar el expediente y pasa a subsanada cuando el solicitante subsana en plazo.
/// </summary>
public sealed class Observacion : IPerteneceAInstitucion
{
    private Observacion()
    {
    }

    public Guid Id { get; private set; }

    public Guid InstitucionId { get; private set; }

    public Guid ExpedienteId { get; private set; }

    /// <summary>Movimiento <c>observado</c> de la hoja de ruta que la abrió.</summary>
    public Guid MovimientoId { get; private set; }

    /// <summary>Motivo en claro; no se guarda así (Infrastructure lo cifra en <see cref="MotivoCifrado"/>).</summary>
    public string? Motivo { get; private set; }

    /// <summary>Motivo cifrado, tal como se guarda (data-model.md <c>observaciones.motivo</c> [C]).</summary>
    public byte[] MotivoCifrado { get; private set; } = [];

    public IReadOnlyList<string> RequisitosObservados { get; private set; } = [];

    public DateTimeOffset PlazoSubsanacionHasta { get; private set; }

    /// <summary>Estado guardado: <c>pendiente</c> o <c>subsanada</c>.</summary>
    public string Estado { get; private set; } = string.Empty;

    public DateTimeOffset ObservadaEn { get; private set; }

    public DateTimeOffset? SubsanadaEn { get; private set; }

    /// <summary>Documentos corregidos enviados con la subsanación (enmienda 19, FR-292); vacío mientras está pendiente.</summary>
    public IReadOnlyList<Guid> AdjuntosDeSubsanacion { get; private set; } = [];

    /// <summary>Movimiento <c>subsanado</c> de la hoja de ruta que la cerró (enmienda 19, FR-292).</summary>
    public Guid? MovimientoSubsanadoId { get; private set; }

    /// <summary>Estado en un instante: una pendiente con el plazo pasado figura <c>vencida</c>.</summary>
    public string EstadoEn(DateTimeOffset ahora)
        => Estado == EstadoDeObservacion.Pendiente && ahora > PlazoSubsanacionHasta ? EstadoDeObservacion.Vencida : Estado;

    /// <summary>Abre una observación pendiente ligada al movimiento <c>observado</c>.</summary>
    internal static Observacion Abrir(
        Guid institucionId, Guid expedienteId, Guid movimientoId, string motivo, IReadOnlyList<string> requisitosObservados,
        DateTimeOffset plazoSubsanacionHasta, DateTimeOffset observadaEn)
        => new()
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = institucionId,
            ExpedienteId = expedienteId,
            MovimientoId = movimientoId,
            Motivo = motivo,
            RequisitosObservados = [.. requisitosObservados],
            PlazoSubsanacionHasta = plazoSubsanacionHasta,
            Estado = EstadoDeObservacion.Pendiente,
            ObservadaEn = observadaEn,
        };

    /// <summary>Cierra la observación con los documentos enviados y el movimiento <c>subsanado</c> (enmienda 19, FR-292).</summary>
    internal void MarcarSubsanada(DateTimeOffset subsanadaEn, Guid movimientoSubsanadoId, IReadOnlyList<Guid> documentos)
    {
        Estado = EstadoDeObservacion.Subsanada;
        SubsanadaEn = subsanadaEn;
        MovimientoSubsanadoId = movimientoSubsanadoId;
        AdjuntosDeSubsanacion = [.. documentos];
    }
}

/// <summary>
/// Lo que deja un movimiento del personal o del administrado: los movimientos de la hoja de ruta en orden de secuencia, las filas
/// de la verificación (solo al verificar) y la observación abierta (solo al observar).
/// </summary>
public sealed record CambioDeGestion(IReadOnlyList<Movimiento> Movimientos)
{
    public IReadOnlyList<VerificacionDeRequisito> Verificaciones { get; init; } = [];

    public Observacion? Observacion { get; init; }

    public Notificaciones.NotificacionDeCasilla? Notificacion { get; init; }

    /// <summary>Firma electrónica simple que deja resolver (FR-246).</summary>
    public Firmas.Firma? Firma { get; init; }
}
