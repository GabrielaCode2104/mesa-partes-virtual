using System.Globalization;
using MesaPartes.Domain.Configuracion;

namespace MesaPartes.Application.Compartido;

/// <summary>
/// Única función de formato de fechas y horas del servidor para lo que lee una persona (T480, RNF-29 b, enmienda 31): la fecha va
/// <c>dd/mm/aaaa</c> y la hora sin cero inicial y con «a. m.» o «p. m.», siempre en la hora de Lima (R-18), por ejemplo
/// <c>07/09/2026 8:00 a. m.</c>. La web tiene su gemela en <c>api/formatoDeFechas.ts</c>.
/// </summary>
public static class FormatoDeFechas
{
    /// <summary>«07/09/2026 8:00 a. m.», un instante en la hora de Lima.</summary>
    public static string FechaYHora(DateTimeOffset instante)
    {
        var lima = CalendarioDeLima.HoraDeLima(instante);
        return $"{Fecha(DateOnly.FromDateTime(lima))} {Hora(TimeOnly.FromDateTime(lima))}";
    }

    /// <summary>«07/09/2026».</summary>
    public static string Fecha(DateOnly fecha) => fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>«8:00 a. m.» o «1:30 p. m.», una hora de pared en reloj de 24 horas.</summary>
    public static string Hora(TimeOnly hora)
    {
        var enDoce = hora.Hour % 12 == 0 ? 12 : hora.Hour % 12;
        return string.Create(CultureInfo.InvariantCulture, $"{enDoce}:{hora.Minute:00} {(hora.Hour < 12 ? "a. m." : "p. m.")}");
    }
}
