using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Identidad;

/// <summary>Estados de un perfil de personal (<c>data-model.md</c> «perfiles_personal»).</summary>
public enum EstadoDePerfil
{
    Invitado,
    Activo,
    DeBaja,
}

/// <summary>Esqueleto de T118: lo implementa T121.</summary>
public sealed class PerfilPersonal
{
    public EstadoDePerfil Estado => throw new NotImplementedException();

    public string Rol => throw new NotImplementedException();

    public Guid? AreaId => throw new NotImplementedException();

    public bool PuedeIniciarSesion => throw new NotImplementedException();

    public static PerfilPersonal Invitar(Guid institucionId, Guid usuarioId, string rol, Guid? areaId) => throw new NotImplementedException();

    public void Activar() => throw new NotImplementedException();

    public void DarDeBaja() => throw new NotImplementedException();

    public Resultado Modificar(string rol, Guid? areaId) => throw new NotImplementedException();
}
