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
/// Observación de mesa de partes (FR-231, FR-263; data-model.md <c>observaciones.*</c>). Esqueleto de T279: se implementa en T286.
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

    /// <summary>Motivo en claro; no se guarda así (Infrastructure lo cifra).</summary>
    public string? Motivo { get; private set; }

    public IReadOnlyList<string> RequisitosObservados { get; private set; } = [];

    public DateTimeOffset PlazoSubsanacionHasta { get; private set; }

    /// <summary>Estado guardado: <c>pendiente</c> o <c>subsanada</c>.</summary>
    public string Estado { get; private set; } = string.Empty;

    public DateTimeOffset ObservadaEn { get; private set; }

    public DateTimeOffset? SubsanadaEn { get; private set; }

    /// <summary>Estado en un instante: una pendiente con el plazo pasado figura <c>vencida</c>.</summary>
    public string EstadoEn(DateTimeOffset ahora) => throw new NotImplementedException("T286");
}

/// <summary>
/// Lo que deja un movimiento del personal o del administrado: los movimientos de la hoja de ruta en orden de secuencia, las filas
/// de la verificación (solo al verificar) y la observación abierta (solo al observar).
/// </summary>
public sealed record CambioDeGestion(IReadOnlyList<Movimiento> Movimientos)
{
    public IReadOnlyList<VerificacionDeRequisito> Verificaciones { get; init; } = [];

    public Observacion? Observacion { get; init; }
}
