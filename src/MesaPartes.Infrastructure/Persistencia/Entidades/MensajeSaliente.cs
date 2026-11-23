namespace MesaPartes.Infrastructure.Persistencia.Entidades;

/// <summary>
/// Mensaje de la bandeja de salida de correo y SMS (T036, R-08, FR-035). El destinatario y los parámetros se guardan
/// cifrados (el cifrado lo conecta T043); los parámetros se eliminan a los 30 días (R-21), por eso admiten nulo.
/// <see cref="InstitucionId"/> es opcional: nulo para mensajes de plataforma.
/// </summary>
/// <remarks>Vive en Infrastructure por el mismo motivo que <see cref="Sesion"/>.</remarks>
public class MensajeSaliente : IConInstitucionOpcional
{
    public const string CanalCorreo = "correo";

    public const string CanalSms = "sms";

    public const string EstadoPendiente = "pendiente";

    public const string EstadoEnviado = "enviado";

    public const string EstadoFallido = "fallido";

    public Guid Id { get; set; }

    public Guid? InstitucionId { get; set; }

    public string Canal { get; set; } = string.Empty;

    public string Plantilla { get; set; } = string.Empty;

    /// <summary>Correo o celular de destino, cifrado.</summary>
    public byte[] Destinatario { get; set; } = [];

    /// <summary>Parámetros de la plantilla, cifrados; nulos tras la purga de 30 días.</summary>
    public byte[]? Parametros { get; set; }

    /// <summary>Destinatario en claro: no se guarda; el interceptor de cifrado lo cifra en <see cref="Destinatario"/> (T043).</summary>
    public string? DestinatarioEnClaro { get; set; }

    /// <summary>Parámetros en claro (texto serializado): no se guardan; se cifran en <see cref="Parametros"/> (T043).</summary>
    public string? ParametrosEnClaro { get; set; }

    public string Estado { get; set; } = EstadoPendiente;

    public int Intentos { get; set; }

    public DateTimeOffset CreadoEn { get; set; }

    /// <summary>
    /// Instante en que se publicó el trabajo de envío; nulo mientras no tenga trabajo asociado. El barrido recurrente
    /// (P025) vuelve a publicar los pendientes que llevan más de 10 minutos sin él.
    /// </summary>
    public DateTimeOffset? PublicadoEn { get; set; }

    public DateTimeOffset? EnviadoEn { get; set; }
}
