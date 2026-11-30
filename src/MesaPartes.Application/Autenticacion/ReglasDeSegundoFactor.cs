using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Autenticacion;

/// <summary>
/// Reglas del segundo factor por rol (T113, FR-021, FR-022, FR-043): es opcional para el administrado y obligatorio para el
/// personal de la institución y para el superadministrador, que no pueden desactivarlo.
/// </summary>
public static class ReglasDeSegundoFactor
{
    public static bool EsObligatorio(string rol)
        => throw new NotImplementedException();

    public static bool PuedeDesactivarlo(string rol)
        => throw new NotImplementedException();
}
