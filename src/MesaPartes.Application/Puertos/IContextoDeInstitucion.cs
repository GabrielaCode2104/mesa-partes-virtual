namespace MesaPartes.Application.Puertos;

/// <summary>
/// Institución activa de la solicitud (o del trabajo en segundo plano). Falla cerrado (R-04, P016): si no hay
/// institución fijada ni un ámbito de plataforma declarado de forma explícita, leer <see cref="InstitucionId"/>
/// lanza <see cref="InvalidOperationException"/>; nunca se usa la clave ni el ámbito de plataforma por defecto.
/// Toda consulta, todo cifrado y todo cálculo de índice ciego pasan por este puerto (principio II, FR-033).
/// </summary>
public interface IContextoDeInstitucion
{
    /// <summary>Hay una institución fijada o se declaró el ámbito de plataforma.</summary>
    bool EstaFijado { get; }

    /// <summary>La solicitud actúa en el ámbito de plataforma (superadministradores), sin institución.</summary>
    bool EsPlataforma { get; }

    /// <summary>
    /// Institución activa. Lanza <see cref="InvalidOperationException"/> si no hay institución fijada o si el
    /// ámbito es de plataforma.
    /// </summary>
    Guid InstitucionId { get; }
}
