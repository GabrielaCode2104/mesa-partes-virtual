namespace MesaPartes.Infrastructure.Persistencia.Entidades;

/// <summary>
/// Sesión de servidor (T036, R-03, FR-018, FR-045). <see cref="InstitucionId"/> nulo solo para el superadministrador
/// (ámbito de plataforma). Es un contenedor de datos; la lógica de vigencias y revocación llega con T061.
/// </summary>
/// <remarks>
/// Vive en Infrastructure porque su institución es opcional (<see cref="IConInstitucionOpcional"/>): la regla de
/// aislamiento de Domain solo admite entidades con <c>InstitucionId</c> que implementen <c>IPerteneceAInstitucion</c>.
/// </remarks>
public class Sesion : IConInstitucionOpcional
{
    public const string EstadoPendienteSegundoFactor = "pendiente_segundo_factor";

    public const string EstadoPendienteConfigurar = "pendiente_configurar";

    public const string EstadoActiva = "activa";

    public const string EstadoRevocada = "revocada";

    public Guid Id { get; set; }

    public Guid? InstitucionId { get; set; }

    public Guid UsuarioId { get; set; }

    /// <summary>
    /// Rol con el que se abrió la sesión (T061); sale de las vigencias y de la autorización. Un cambio de rol revoca la sesión.
    /// </summary>
    public string Rol { get; set; } = "administrado";

    /// <summary>Hash SHA-256 (base64url) del secreto de la cookie; el secreto nunca se guarda (T061).</summary>
    public string TokenHash { get; set; } = string.Empty;

    public string Estado { get; set; } = EstadoPendienteSegundoFactor;

    public DateTimeOffset CreadaEn { get; set; }

    public DateTimeOffset UltimoUso { get; set; }

    /// <summary>Vencimiento por inactividad (R-03).</summary>
    public DateTimeOffset ExpiraInactividad { get; set; }

    /// <summary>Vencimiento absoluto desde la creación (R-03).</summary>
    public DateTimeOffset ExpiraAbsoluta { get; set; }

    /// <summary>Instante de la revocación; solo con estado <see cref="EstadoRevocada"/>.</summary>
    public DateTimeOffset? RevocadaEn { get; set; }

    public string? MotivoRevocacion { get; set; }
}
