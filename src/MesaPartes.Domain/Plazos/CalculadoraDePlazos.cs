using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;

namespace MesaPartes.Domain.Plazos;

/// <summary>Situación de un plazo frente al reloj (FR-256).</summary>
public enum EstadoDelPlazo
{
    /// <summary>Aún no llega el día del vencimiento.</summary>
    EnPlazo,

    /// <summary>Es el día del vencimiento y todavía no pasó la hora de cierre.</summary>
    PorVencer,

    /// <summary>Ya pasó el vencimiento.</summary>
    Vencido,
}

/// <summary>Resultado de un cómputo: dónde empezó a contar realmente, cuándo vence y desde cuándo está por vencer.</summary>
/// <param name="InicioEfectivo">Primer momento hábil desde el instante pedido; su día de Lima es el día cero, que no se cuenta.</param>
/// <param name="VenceEn">Cierre del último tramo de atención del último día contado.</param>
/// <param name="PorVencerDesde">Inicio, en Lima, del día del vencimiento.</param>
public sealed record PlazoCalculado(DateTimeOffset InicioEfectivo, DateTimeOffset VenceEn, DateTimeOffset PorVencerDesde)
{
    /// <summary>Estado del plazo en un instante: «vencido» solo después del instante de vencimiento (R-208).</summary>
    public EstadoDelPlazo EstadoEn(DateTimeOffset ahoraUtc)
    {
        if (ahoraUtc > VenceEn)
        {
            return EstadoDelPlazo.Vencido;
        }

        return ahoraUtc >= PorVencerDesde ? EstadoDelPlazo.PorVencer : EstadoDelPlazo.EnPlazo;
    }
}

/// <summary>
/// Cómputo de plazos en días hábiles (FR-241, FR-242, R-208). Función pura: recibe el horario y los días inhábiles de la
/// institución (los datos que envuelve el calendario del módulo 1) y no accede a datos ni al reloj. Las fechas y horas de pared
/// son las de America/Lima.
/// </summary>
public static class CalculadoraDePlazos
{
    /// <summary>Tope de días de calendario que se recorren antes de rendirse (evita un ciclo si casi todo es inhábil).</summary>
    private const int LimiteDeDiasDeBusqueda = 3650;

    /// <summary>
    /// Calcula el vencimiento de un plazo de <paramref name="diasHabiles"/> desde <paramref name="inicioUtc"/>: si el instante cae
    /// fuera de atención, el cómputo empieza en el siguiente momento hábil; el día cero no se cuenta; el plazo vence al cierre del
    /// último tramo del último día contado. Errores: <c>plazo_invalido</c>, <c>sin_horario_de_atencion</c> y <c>sin_dias_habiles</c>.
    /// </summary>
    public static Resultado<PlazoCalculado> Calcular(
        DateTimeOffset inicioUtc, int diasHabiles, HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles)
    {
        ArgumentNullException.ThrowIfNull(horario);
        ArgumentNullException.ThrowIfNull(diasInhabiles);

        if (diasHabiles < 0)
        {
            return Resultado.Fallo<PlazoCalculado>(ErrorDeDominio.Validacion("plazo_invalido", "El plazo en días hábiles no puede ser negativo."));
        }

        if (horario.Tramos.Count == 0)
        {
            return Resultado.Fallo<PlazoCalculado>(ErrorDeDominio.Validacion(
                "sin_horario_de_atencion", "La institución no definió su horario de atención, así que no se pueden calcular plazos."));
        }

        var inicio = ProximoMomentoHabil(inicioUtc, horario, diasInhabiles);
        if (inicio is null)
        {
            return SinDiasHabiles();
        }

        var diaCero = DateOnly.FromDateTime(CalendarioDeLima.HoraDeLima(inicio.Value));
        var fecha = diaCero;
        var contados = 0;
        for (var recorridos = 0; contados < diasHabiles; recorridos++)
        {
            if (recorridos > LimiteDeDiasDeBusqueda)
            {
                return SinDiasHabiles();
            }

            fecha = fecha.AddDays(1);
            if (EsDiaHabil(fecha, horario, diasInhabiles))
            {
                contados++;
            }
        }

        var cierre = horario.Tramos.Where(t => t.DiaSemana == HorarioDeAtencion.NumeroDeDia(fecha)).Max(t => t.Cierre);
        return Resultado.Exito(new PlazoCalculado(
            inicio.Value,
            CalendarioDeLima.InstanteUtc(fecha, cierre),
            CalendarioDeLima.InstanteUtc(fecha, TimeOnly.MinValue)));
    }

    /// <summary>
    /// Días hábiles completos que quedan entre un instante y un vencimiento (R-208, FR-243): cuenta los días hábiles después del
    /// día cero de <paramref name="desdeUtc"/> hasta el del vencimiento, inclusive. Cero si el vencimiento es ese mismo día o ya pasó.
    /// El día cero es el del siguiente momento hábil, el mismo que usa <see cref="Calcular"/> al reanudar (enmienda 19): observar
    /// y subsanar sin tiempo hábil de por medio no cambia el vencimiento, y el período suspendido no cuenta.
    /// </summary>
    public static int DiasHabilesRestantes(
        DateTimeOffset desdeUtc, DateTimeOffset venceEnUtc, HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles)
    {
        ArgumentNullException.ThrowIfNull(horario);
        ArgumentNullException.ThrowIfNull(diasInhabiles);

        var diaCero = ProximoMomentoHabil(desdeUtc, horario, diasInhabiles) ?? desdeUtc;
        var desde = DateOnly.FromDateTime(CalendarioDeLima.HoraDeLima(diaCero));
        var vence = DateOnly.FromDateTime(CalendarioDeLima.HoraDeLima(venceEnUtc));
        var dias = 0;
        for (var fecha = desde.AddDays(1); fecha <= vence; fecha = fecha.AddDays(1))
        {
            if (EsDiaHabil(fecha, horario, diasInhabiles))
            {
                dias++;
            }
        }

        return dias;
    }

    /// <summary>
    /// Un día es hábil si es de lunes a viernes, no es feriado nacional, no es día inhábil de la institución y el horario tiene
    /// al menos un tramo para su día de la semana (enmienda 9, FR-241, FR-275). Un tramo en sábado o domingo no lo vuelve hábil.
    /// </summary>
    internal static bool EsDiaHabil(DateOnly fecha, HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles)
        => fecha.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)
            && !FeriadosNacionales.EsFeriado(fecha)
            && !diasInhabiles.Contains(fecha)
            && horario.Tramos.Any(t => t.DiaSemana == HorarioDeAtencion.NumeroDeDia(fecha));

    /// <summary>El mismo instante si hay atención; si no, la apertura del siguiente tramo de un día hábil (nulo si no hay ninguno cerca).</summary>
    private static DateTimeOffset? ProximoMomentoHabil(DateTimeOffset instanteUtc, HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles)
    {
        var lima = CalendarioDeLima.HoraDeLima(instanteUtc);
        var fecha = DateOnly.FromDateTime(lima);
        var hora = TimeOnly.FromDateTime(lima);

        for (var recorridos = 0; recorridos <= LimiteDeDiasDeBusqueda; recorridos++)
        {
            if (EsDiaHabil(fecha, horario, diasInhabiles))
            {
                var tramosDelDia = horario.Tramos.Where(t => t.DiaSemana == HorarioDeAtencion.NumeroDeDia(fecha)).OrderBy(t => t.Apertura);
                foreach (var tramo in tramosDelDia)
                {
                    if (hora >= tramo.Apertura && hora < tramo.Cierre)
                    {
                        // El primer día conserva el instante original; los siguientes empiezan a las 00:00 y solo llegan aquí si abren a esa hora.
                        return recorridos == 0 ? instanteUtc : CalendarioDeLima.InstanteUtc(fecha, hora);
                    }

                    if (hora < tramo.Apertura)
                    {
                        return CalendarioDeLima.InstanteUtc(fecha, tramo.Apertura);
                    }
                }
            }

            fecha = fecha.AddDays(1);
            hora = TimeOnly.MinValue;
        }

        return null;
    }

    private static Resultado<PlazoCalculado> SinDiasHabiles()
        => Resultado.Fallo<PlazoCalculado>(ErrorDeDominio.Validacion(
            "sin_dias_habiles", "No hay días hábiles disponibles para calcular el plazo. Revise el horario y los días inhábiles."));
}
