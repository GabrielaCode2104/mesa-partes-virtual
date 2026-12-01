using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Autenticacion;

/// <summary>
/// Reglas del segundo factor por rol (T112, T113, FR-021, FR-022, FR-043): es opcional para el administrado y obligatorio para el
/// personal de la institución y para el superadministrador, que no pueden desactivarlo.
/// </summary>
public static class ReglasDeSegundoFactor
{
    /// <summary>Todo rol que no sea el de administrado lo exige; un rol desconocido también, por prudencia.</summary>
    public static bool EsObligatorio(string rol) => rol != Roles.Administrado;

    public static bool PuedeDesactivarlo(string rol) => !EsObligatorio(rol);
}
