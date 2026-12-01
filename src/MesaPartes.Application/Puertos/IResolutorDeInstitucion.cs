namespace MesaPartes.Application.Puertos;

/// <summary>Institución encontrada a partir de su subdominio.</summary>
/// <param name="InstitucionId">Identificador de la institución.</param>
/// <param name="EstaActiva">Falso si la institución está desactivada (FR-005).</param>
public sealed record InstitucionResuelta(Guid InstitucionId, bool EstaActiva);

/// <summary>
/// Resuelve el subdominio de acceso a una institución (R-02, FR-004). La búsqueda ocurre antes de que exista contexto
/// de institución, por eso la implementación usa la función <c>SECURITY DEFINER</c> <c>resolver_subdominio</c>, que
/// devuelve solo el identificador y el estado. No hay historial de subdominios en esta entrega (FR-042 diferido).
/// </summary>
public interface IResolutorDeInstitucion
{
    /// <summary>Devuelve la institución del subdominio, o nulo si no existe.</summary>
    Task<InstitucionResuelta?> ResolverAsync(string subdominio, CancellationToken cancelacion);
}
