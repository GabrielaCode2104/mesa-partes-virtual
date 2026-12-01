using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Verificacion;

/// <summary>
/// Código de verificación de un solo uso por canal y propósito (T036, FR-001, FR-009, FR-013, R-06). Solo se guarda su
/// hash, nunca el código. Es un contenedor de datos; las reglas (vigencia, intentos, reenvíos) llegan con T054 y T055.
/// </summary>
public class CodigoVerificacion : IPerteneceAInstitucion
{
    public const string CanalCorreo = "correo";

    public const string CanalSms = "sms";

    public const string PropositoRegistro = "registro";

    public const string PropositoActivacionInvitacion = "activacion_invitacion";

    public Guid Id { get; set; }

    public Guid InstitucionId { get; set; }

    /// <summary>Cuenta a la que pertenece el código, si ya existe.</summary>
    public Guid? UsuarioId { get; set; }

    /// <summary>Registro pendiente al que pertenece (propósito <see cref="PropositoRegistro"/>).</summary>
    public Guid? RegistroPendienteId { get; set; }

    /// <summary>Invitación a la que pertenece (propósito <see cref="PropositoActivacionInvitacion"/>).</summary>
    public Guid? InvitacionId { get; set; }

    /// <summary><see cref="CanalCorreo"/> o <see cref="CanalSms"/>.</summary>
    public string Canal { get; set; } = string.Empty;

    /// <summary><see cref="PropositoRegistro"/> o <see cref="PropositoActivacionInvitacion"/>.</summary>
    public string Proposito { get; set; } = string.Empty;

    /// <summary>Hash del código de 6 dígitos; nunca el código.</summary>
    public string CodigoHash { get; set; } = string.Empty;

    /// <summary>Intentos fallidos de verificación; el máximo es 5 (R-06).</summary>
    public int Intentos { get; set; }

    /// <summary>
    /// Índice ciego del destino (correo o celular) con la clave de la institución; nunca el destino (T055). Sirve para
    /// contar los envíos por destino. Nulo en las filas anteriores a T055.
    /// </summary>
    public string? DestinoIdx { get; set; }

    /// <summary>Instante de emisión: con <see cref="DestinoIdx"/> sostiene la espera y el máximo por hora (T055).</summary>
    public DateTimeOffset CreadoEn { get; set; }

    public DateTimeOffset ExpiraEn { get; set; }

    /// <summary>Instante en que se usó el código; nulo mientras no se haya usado.</summary>
    public DateTimeOffset? UsadoEn { get; set; }
}
