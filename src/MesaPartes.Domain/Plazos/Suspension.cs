using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;

namespace MesaPartes.Domain.Plazos;

/// <summary>
/// Suspensión del plazo de un expediente por una observación (FR-243, R-208): guarda los días hábiles completos que quedaban hasta
/// el vencimiento. Al subsanar, el vencimiento se recalcula desde ese momento con esos días; el período suspendido no cuenta.
/// </summary>
/// <param name="SuspendidaEn">Instante de la observación.</param>
/// <param name="DiasRestantes">Días hábiles posteriores al día de la observación, hasta el día del vencimiento inclusive.</param>
public sealed record Suspension(DateTimeOffset SuspendidaEn, int DiasRestantes)
{
    /// <summary>
    /// Cuenta los días hábiles que van después del día cero de la observación hasta el día del vencimiento inclusive, con la regla
    /// de <see cref="CalculadoraDePlazos.DiasHabilesRestantes"/>: el día cero es el del siguiente momento hábil (enmienda 19), así
    /// que dentro del horario la hora no cambia el resultado. Observar el día del vencimiento o después deja cero.
    /// </summary>
    public static Suspension Crear(
        DateTimeOffset suspendidaEn, DateTimeOffset venceEn, HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles)
        => new(suspendidaEn, CalculadoraDePlazos.DiasHabilesRestantes(suspendidaEn, venceEn, horario, diasInhabiles));

    /// <summary>Recalcula el vencimiento desde el instante de la subsanación con los días que quedaban, con la misma regla de cómputo.</summary>
    public Resultado<PlazoCalculado> Reanudar(
        DateTimeOffset reanudadaEn, HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles)
        => CalculadoraDePlazos.Calcular(reanudadaEn, DiasRestantes, horario, diasInhabiles);
}
