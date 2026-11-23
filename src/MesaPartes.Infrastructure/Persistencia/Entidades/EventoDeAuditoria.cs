namespace MesaPartes.Infrastructure.Persistencia.Entidades;

/// <summary>
/// Evento de auditoría (T049, FR-036, R-12): historial de solo inserción, sin datos personales en claro. Las personas y las
/// entidades se referencian por identificador. <see cref="InstitucionId"/> es nulo para los eventos de plataforma.
/// </summary>
/// <remarks>
/// Vive en Infrastructure por la misma razón que <see cref="Sesion"/>: su institución es opcional
/// (<see cref="IConInstitucionOpcional"/>) y la regla de aislamiento de Domain solo admite entidades con
/// <c>InstitucionId</c> obligatorio. El catálogo de acciones y los resultados sí viven en <c>Domain/Auditoria</c>.
/// </remarks>
public class EventoDeAuditoria : IConInstitucionOpcional
{
    public Guid Id { get; set; }

    public Guid? InstitucionId { get; set; }

    public DateTimeOffset OcurrioEn { get; set; }

    public Guid? ActorUsuarioId { get; set; }

    public string? ActorRol { get; set; }

    /// <summary>Acción del catálogo cerrado (<c>MesaPartes.Domain.Auditoria.CatalogoDeAcciones</c>).</summary>
    public string Accion { get; set; } = string.Empty;

    public string? EntidadTipo { get; set; }

    public Guid? EntidadId { get; set; }

    public string Resultado { get; set; } = string.Empty;

    public string? Motivo { get; set; }

    /// <summary>HMAC de la IP de origen con la clave de plataforma; nunca la IP en claro.</summary>
    public string? HuellaOrigen { get; set; }

    public string? CorrelacionId { get; set; }
}
