using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Configuracion;

/// <summary>Tramo de atención de un día de la semana (1 lunes a 7 domingo).</summary>
public sealed record TramoDeAtencion(int DiaSemana, TimeOnly Apertura, TimeOnly Cierre);

/// <summary>
/// Fila de <c>horarios_tramos</c> (T121, FR-030): un tramo de atención de un día de la semana de una institución. El horario
/// completo se reemplaza en una sola operación (<see cref="HorarioDeAtencion"/>).
/// </summary>
public class TramoDeHorario : IPerteneceAInstitucion
{
    public Guid Id { get; set; }

    public Guid InstitucionId { get; set; }

    /// <summary>1 lunes a 7 domingo.</summary>
    public int DiaSemana { get; set; }

    public TimeOnly HoraApertura { get; set; }

    public TimeOnly HoraCierre { get; set; }
}

/// <summary>
/// Horario de atención por día de la semana (T121, FR-030): sin tramos superpuestos y con cierre posterior a la apertura. Un día
/// sin tramos es un día sin atención; un horario sin tramos significa que la institución no definió atención.
/// </summary>
public sealed class HorarioDeAtencion
{
    public const string CodigoDeError = "horario_invalido";

    private HorarioDeAtencion(IReadOnlyList<TramoDeAtencion> tramos)
    {
        Tramos = tramos;
    }

    /// <summary>Tramos ordenados por día y por hora de apertura.</summary>
    public IReadOnlyList<TramoDeAtencion> Tramos { get; }

    /// <summary>Valida los tramos y los ordena; devuelve <c>horario_invalido</c> con el motivo si alguno no cumple las reglas.</summary>
    public static Resultado<HorarioDeAtencion> Crear(IEnumerable<TramoDeAtencion> tramos)
    {
        ArgumentNullException.ThrowIfNull(tramos);
        var lista = tramos.ToList();

        foreach (var tramo in lista)
        {
            if (tramo.DiaSemana is < 1 or > 7)
            {
                return Invalido("El día de la semana debe ir de 1 (lunes) a 7 (domingo).");
            }

            if (tramo.Cierre <= tramo.Apertura)
            {
                return Invalido($"En el tramo del {NombreDelDia(tramo.DiaSemana)}, la hora de cierre debe ser posterior a la de apertura.");
            }
        }

        var ordenados = lista.OrderBy(t => t.DiaSemana).ThenBy(t => t.Apertura).ToList();
        for (var i = 1; i < ordenados.Count; i++)
        {
            var anterior = ordenados[i - 1];
            var actual = ordenados[i];
            if (anterior.DiaSemana == actual.DiaSemana && actual.Apertura < anterior.Cierre)
            {
                return Invalido($"Dos tramos del {NombreDelDia(actual.DiaSemana)} se superponen. Corrija las horas para que uno termine antes de que empiece el otro.");
            }
        }

        return Resultado.Exito(new HorarioDeAtencion(ordenados));
    }

    /// <summary>Indica si la hora cae dentro de un tramo del día (la apertura entra; el cierre, no).</summary>
    public bool EstaEnHorario(int diaSemana, TimeOnly hora)
        => Tramos.Any(t => t.DiaSemana == diaSemana && hora >= t.Apertura && hora < t.Cierre);

    /// <summary>Número del día de la semana de una fecha: 1 lunes a 7 domingo.</summary>
    public static int NumeroDeDia(DateOnly fecha)
        => fecha.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)fecha.DayOfWeek;

    private static Resultado<HorarioDeAtencion> Invalido(string mensaje)
        => Resultado.Fallo<HorarioDeAtencion>(ErrorDeDominio.Validacion(CodigoDeError, mensaje));

    private static string NombreDelDia(int dia) => dia switch
    {
        1 => "lunes",
        2 => "martes",
        3 => "miércoles",
        4 => "jueves",
        5 => "viernes",
        6 => "sábado",
        _ => "domingo",
    };
}
