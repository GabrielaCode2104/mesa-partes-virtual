using MesaPartes.Domain.Auditoria;

namespace MesaPartes.Application.Auditoria;

/// <summary>
/// Datos de un evento que se quiere auditar (FR-036, R-12). No admite datos personales: las personas y las entidades se
/// referencian por identificador, nunca por DNI, nombres, correo ni celular, y el <see cref="Motivo"/> es un texto
/// breve de la acción sin esos datos. La dirección IP solo sirve para calcular la huella de origen y nunca se guarda.
/// </summary>
public sealed record SolicitudDeAuditoria
{
    /// <summary>Longitud máxima del motivo (texto libre acotado, R-12).</summary>
    public const int LongitudMaximaDelMotivo = 200;

    public SolicitudDeAuditoria(string accion, string resultado)
    {
        if (!CatalogoDeAcciones.EsValida(accion))
        {
            throw new ArgumentException($"La acción '{accion}' no está en el catálogo de auditoría.", nameof(accion));
        }

        if (!ResultadoDeAuditoria.EsValido(resultado))
        {
            throw new ArgumentException($"El resultado '{resultado}' no es válido para la auditoría.", nameof(resultado));
        }

        Accion = accion;
        Resultado = resultado;
    }

    /// <summary>Acción del catálogo cerrado.</summary>
    public string Accion { get; }

    /// <summary><see cref="ResultadoDeAuditoria.Exito"/> o <see cref="ResultadoDeAuditoria.Fallo"/>.</summary>
    public string Resultado { get; }

    /// <summary>Usuario que actúa; nulo si no hay sesión (por ejemplo, un inicio de sesión fallido).</summary>
    public Guid? ActorUsuarioId { get; init; }

    /// <summary>Rol con el que actúa.</summary>
    public string? ActorRol { get; init; }

    /// <summary>Tipo de la entidad afectada (por ejemplo <c>usuario</c>, <c>area</c>).</summary>
    public string? EntidadTipo { get; init; }

    /// <summary>Identificador de la entidad afectada.</summary>
    public Guid? EntidadId { get; init; }

    /// <summary>Motivo breve sin datos personales; máximo <see cref="LongitudMaximaDelMotivo"/> caracteres.</summary>
    public string? Motivo
    {
        get;
        init
        {
            if (value is { Length: > LongitudMaximaDelMotivo })
            {
                throw new ArgumentException(
                    $"El motivo no puede superar {LongitudMaximaDelMotivo} caracteres.", nameof(value));
            }

            field = value;
        }
    }

    /// <summary>Dirección IP de origen; solo para calcular la huella, nunca se guarda.</summary>
    public string? DireccionIp { get; init; }

    /// <summary>Identificador de correlación de la solicitud.</summary>
    public string? CorrelacionId { get; init; }
}
