using System.Globalization;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;

namespace MesaPartes.Application.Administracion;

/// <summary>
/// Horario de atención y días inhábiles de una institución (T124, FR-032): lo que los demás módulos usan para calcular plazos y
/// horarios de notificación. Las fechas y horas son las de America/Lima (R-18).
/// </summary>
public sealed class CalendarioDeLaInstitucion(HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles)
{
    /// <summary>Institución sin horario ni días inhábiles definidos.</summary>
    public static CalendarioDeLaInstitucion SinConfigurar { get; } = new(HorarioDeAtencion.Crear([]).Valor, new HashSet<DateOnly>());

    public HorarioDeAtencion Horario { get; } = horario;

    public IReadOnlySet<DateOnly> DiasInhabiles { get; } = diasInhabiles;

    public bool EsDiaInhabil(DateOnly fecha) => DiasInhabiles.Contains(fecha);

    /// <summary>Un día tiene atención si no es inhábil y el horario tiene al menos un tramo para su día de la semana.</summary>
    public bool HayAtencionEn(DateOnly fecha)
        => !EsDiaInhabil(fecha) && Horario.Tramos.Any(t => t.DiaSemana == HorarioDeAtencion.NumeroDeDia(fecha));

    /// <summary>Indica si la institución atiende en el instante (que se lleva a la fecha y hora de Lima).</summary>
    public bool EstaAbierto(DateTimeOffset instanteUtc)
    {
        var lima = CalendarioDeLima.HoraDeLima(instanteUtc);
        var fecha = DateOnly.FromDateTime(lima);
        return !EsDiaInhabil(fecha) && Horario.EstaEnHorario(HorarioDeAtencion.NumeroDeDia(fecha), TimeOnly.FromDateTime(lima));
    }
}

/// <summary>Consulta y reemplazo del horario de atención de la institución del contexto (T124, FR-030).</summary>
public interface IHorarioDeAtencion
{
    /// <summary>Tramos del horario, ordenados por día y hora de apertura.</summary>
    Task<IReadOnlyList<TramoDeAtencion>> ObtenerAsync(CancellationToken cancelacion);

    /// <summary>
    /// Reemplaza el horario completo en una sola operación y lo audita. Error: <c>horario_invalido</c> (tramos superpuestos o con
    /// cierre anterior a la apertura); en ese caso no cambia nada.
    /// </summary>
    Task<Resultado<IReadOnlyList<TramoDeAtencion>>> ReemplazarAsync(
        Guid actorId, IReadOnlyList<TramoDeAtencion> tramos, string? direccionIp, CancellationToken cancelacion);
}

/// <summary>
/// Rechazo de un horario sin tramos cuando la institución tiene trámites activos (FR-264, enmienda 11 del módulo 1): sin horario no
/// hay con qué contar los plazos. El error lleva el total y la lista (hasta <see cref="MaximoEnLaLista"/>) para que la persona sepa
/// cuáles desactivar.
/// </summary>
public static class HorarioConTramitesActivos
{
    public const string Codigo = "horario_con_tramites_activos";

    /// <summary>Cantidad máxima de trámites que se listan en el rechazo.</summary>
    public const int MaximoEnLaLista = 20;

    /// <summary>Error base, sin la lista.</summary>
    public static ErrorDeDominio Error { get; } = ErrorDeDominio.Conflicto(
        Codigo,
        "No se puede dejar a la institución sin horario de atención mientras tenga trámites activos. Desactive esos trámites antes de quitar el horario.");

    /// <summary>Error con el total y los trámites activos que deben desactivarse.</summary>
    public static ErrorDeDominio Con(MesaPartes.Application.Puertos.TramitesActivos activos)
    {
        ArgumentNullException.ThrowIfNull(activos);
        return Error.ConExtensiones(new Dictionary<string, object>
        {
            ["totalTramitesActivos"] = activos.Total,
            ["tramitesActivos"] = activos.Primeros.Take(MaximoEnLaLista).Select(t => new { id = t.Id, nombre = t.Nombre }).ToList(),
        });
    }
}

/// <summary>Lectura de las horas del contrato (<c>HH:mm</c>).</summary>
public static class ReglasDeHorario
{
    /// <summary>Convierte un tramo del contrato en un tramo del dominio; <c>horario_invalido</c> si las horas no son <c>HH:mm</c>.</summary>
    public static Resultado<TramoDeAtencion> LeerTramo(int diaSemana, string? horaApertura, string? horaCierre)
    {
        if (!TimeOnly.TryParseExact(horaApertura, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var apertura)
            || !TimeOnly.TryParseExact(horaCierre, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var cierre))
        {
            return Resultado.Fallo<TramoDeAtencion>(ErrorDeDominio.Validacion(
                HorarioDeAtencion.CodigoDeError, "Las horas de apertura y de cierre deben escribirse como HH:mm, por ejemplo 08:00."));
        }

        return Resultado.Exito(new TramoDeAtencion(diaSemana, apertura, cierre));
    }

    /// <summary>Texto <c>HH:mm</c> de una hora.</summary>
    public static string Formatear(TimeOnly hora) => hora.ToString("HH:mm", CultureInfo.InvariantCulture);
}
