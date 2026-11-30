using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Configuracion;

/// <summary>Esqueleto de T118: lo implementa T121.</summary>
public sealed class DiaInhabil
{
    public DateOnly Fecha => throw new NotImplementedException();

    public string Motivo => throw new NotImplementedException();

    public static Resultado<DiaInhabil> Crear(DateOnly fecha, string? motivo, DateOnly hoy) => throw new NotImplementedException();

    public static bool PuedeModificarse(DateOnly fecha, DateOnly hoy) => throw new NotImplementedException();
}

/// <summary>Esqueleto de T118: lo implementa T121.</summary>
public static class CalendarioDeLima
{
    public static DateOnly Hoy(IReloj reloj) => throw new NotImplementedException();
}
