using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Identidad;

/// <summary>
/// Casilla electrónica gratuita de un administrado en una institución (T093, FR-014, FR-016, FR-017). Es única por cuenta e
/// institución y se crea en la misma transacción que activa la cuenta. En este módulo no tiene contenido: las solicitudes,
/// notificaciones y documentos llegan en módulos posteriores.
/// </summary>
public class Casilla : IPerteneceAInstitucion
{
    public const string EstadoActiva = "activa";

    public const string EstadoCerrada = "cerrada";

    public Guid Id { get; set; }

    public Guid InstitucionId { get; set; }

    public Guid UsuarioId { get; set; }

    public string Estado { get; set; } = EstadoActiva;

    public DateTimeOffset ActivadaEn { get; set; }

    public static Casilla Activar(Guid institucionId, Guid usuarioId, DateTimeOffset ahora)
        => new() { Id = Guid.CreateVersion7(), InstitucionId = institucionId, UsuarioId = usuarioId, Estado = EstadoActiva, ActivadaEn = ahora };
}
