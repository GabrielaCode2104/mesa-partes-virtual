using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Configuracion;

/// <summary>Tramo de atención de un día de la semana (1 lunes a 7 domingo) de <c>horarios_tramos</c>.</summary>
public sealed record TramoDeAtencion(int DiaSemana, TimeOnly Apertura, TimeOnly Cierre);

/// <summary>Esqueleto de T118: lo implementa T121.</summary>
public sealed class HorarioDeAtencion
{
    public IReadOnlyList<TramoDeAtencion> Tramos => throw new NotImplementedException();

    public static Resultado<HorarioDeAtencion> Crear(IEnumerable<TramoDeAtencion> tramos) => throw new NotImplementedException();

    public bool EstaEnHorario(int diaSemana, TimeOnly hora) => throw new NotImplementedException();

    public static int NumeroDeDia(DateOnly fecha) => throw new NotImplementedException();
}
