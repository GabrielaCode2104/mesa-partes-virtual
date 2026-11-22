namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>
/// Entidad de institución cuyo <c>institucion_id</c> es opcional: nulo significa «ámbito de plataforma»
/// (superadministradores, sus sesiones y los mensajes de plataforma). No usa <c>IPerteneceAInstitucion</c>
/// (que exige institución) ni vive en Domain, donde la regla de aislamiento solo admite la entidad de plataforma
/// <c>ClaveInstitucion</c>. <see cref="MesaPartesDbContext"/> le aplica un filtro global propio: en una institución
/// solo se ven las filas de esa institución; en el ámbito de plataforma, solo las de institución nula.
/// </summary>
public interface IConInstitucionOpcional
{
    /// <summary>Institución dueña de la fila; nulo en el ámbito de plataforma.</summary>
    Guid? InstitucionId { get; }
}
