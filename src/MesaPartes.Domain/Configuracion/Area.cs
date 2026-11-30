using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Configuracion;

/// <summary>Esqueleto de T118: lo implementa T121.</summary>
public sealed class Area
{
    public string Nombre => throw new NotImplementedException();

    public string? Descripcion => throw new NotImplementedException();

    public bool Activa => throw new NotImplementedException();

    public static Resultado<Area> Crear(Guid institucionId, string? nombre, string? descripcion) => throw new NotImplementedException();

    public void Desactivar() => throw new NotImplementedException();

    public static bool MismoNombre(string a, string b) => throw new NotImplementedException();
}

/// <summary>Esqueleto de T118: lo implementa T121.</summary>
public static class ReglasDePersonal
{
    public static ErrorDeDominio? Validar(string? rol, Guid? areaId) => throw new NotImplementedException();
}
