namespace MesaPartes.Domain.Compartido;

/// <summary>
/// Marca las entidades que pertenecen a una institución. Toda entidad con <c>InstitucionId</c> debe implementarla:
/// Infrastructure le aplica el filtro global de consultas y la base de datos le aplica la política RLS
/// (principio II, FR-033). Una prueba de arquitectura comprueba esta regla.
/// </summary>
public interface IPerteneceAInstitucion
{
    /// <summary>Institución a la que pertenece la entidad.</summary>
    Guid InstitucionId { get; }
}
