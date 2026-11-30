using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;

namespace MesaPartes.Domain.Identidad;

/// <summary>Estados de un perfil de personal (<c>data-model.md</c> «perfiles_personal»): invitado → activo → de baja.</summary>
public enum EstadoDePerfil
{
    Invitado,
    Activo,
    DeBaja,
}

/// <summary>
/// Perfil de personal de una cuenta (T121, FR-024, FR-028, FR-029): un único rol y a lo sumo un área. La baja conserva el perfil
/// (historial) y no afecta el perfil de administrado ni la casilla de la cuenta; la persona dada de baja no inicia sesión como
/// personal.
/// </summary>
public class PerfilPersonal : IPerteneceAInstitucion
{
    public Guid Id { get; set; }

    public Guid InstitucionId { get; set; }

    public Guid UsuarioId { get; set; }

    public string Rol { get; set; } = string.Empty;

    public Guid? AreaId { get; set; }

    public EstadoDePerfil Estado { get; set; }

    public bool PuedeIniciarSesion => Estado == EstadoDePerfil.Activo;

    /// <summary>Crea un perfil en estado <see cref="EstadoDePerfil.Invitado"/> (la invitación aún no se activó).</summary>
    public static PerfilPersonal Invitar(Guid institucionId, Guid usuarioId, string rol, Guid? areaId)
        => new()
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = institucionId,
            UsuarioId = usuarioId,
            Rol = rol,
            AreaId = areaId,
            Estado = EstadoDePerfil.Invitado,
        };

    /// <summary>Pasa de invitado a activo (al activar la invitación). Un perfil de baja no se reactiva: requiere una invitación nueva.</summary>
    public void Activar()
    {
        if (Estado == EstadoDePerfil.DeBaja)
        {
            throw new InvalidOperationException("Un perfil de baja no se reactiva: se necesita una invitación nueva.");
        }

        Estado = EstadoDePerfil.Activo;
    }

    /// <summary>Da de baja el perfil; conserva el historial.</summary>
    public void DarDeBaja() => Estado = EstadoDePerfil.DeBaja;

    /// <summary>Cambia el rol y el área validando <see cref="ReglasDePersonal"/>; si no son válidos no cambia nada.</summary>
    public Resultado Modificar(string rol, Guid? areaId)
    {
        var error = ReglasDePersonal.Validar(rol, areaId);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        Rol = rol;
        AreaId = areaId;
        return Resultado.Exito();
    }
}
