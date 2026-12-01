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
    /// Cuenta los días hábiles que van después del día de Lima de la observación hasta el día del vencimiento inclusive; el día de la
    /// observación nunca cuenta, así que la hora dentro del día no cambia el resultado. Observar el día del vencimiento o después
    /// deja cero.
    /// </summary>
    public static Suspension Crear(
        DateTimeOffset suspendidaEn, DateTimeOffset venceEn, HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles)
    {
        ArgumentNullException.ThrowIfNull(horario);
        ArgumentNullException.ThrowIfNull(diasInhabiles);

        var diaDeLaObservacion = DateOnly.FromDateTime(CalendarioDeLima.HoraDeLima(suspendidaEn));
        var diaDelVencimiento = DateOnly.FromDateTime(CalendarioDeLima.HoraDeLima(venceEn));

        var restantes = 0;
        for (var fecha = diaDeLaObservacion.AddDays(1); fecha <= diaDelVencimiento; fecha = fecha.AddDays(1))
        {
            if (CalculadoraDePlazos.EsDiaHabil(fecha, horario, diasInhabiles))
            {
                restantes++;
            }
        }

        return new Suspension(suspendidaEn, restantes);
    }

    /// <summary>Recalcula el vencimiento desde el instante de la subsanación con los días que quedaban, con la misma regla de cómputo.</summary>
    public Resultado<PlazoCalculado> Reanudar(
        DateTimeOffset reanudadaEn, HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles)
        => CalculadoraDePlazos.Calcular(reanudadaEn, DiasRestantes, horario, diasInhabiles);
}
