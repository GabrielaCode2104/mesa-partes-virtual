namespace MesaPartes.Domain.Seguridad;

/// <summary>
/// Clave de datos (DEK) y clave de índice de una institución, envueltas con la clave maestra de Key Vault (R-05, T034).
/// Una institución tiene una fila por versión y una sola activa; las versiones anteriores se conservan para descifrar
/// los datos antiguos. No contiene ninguna clave en claro.
/// </summary>
/// <remarks>
/// Es una entidad de <b>plataforma</b>: solo la lee el servicio de cifrado con su rol propio. Por eso la institución
/// dueña se llama <see cref="InstitucionPropietariaId"/> y no <c>InstitucionId</c>: no implementa
/// <c>IPerteneceAInstitucion</c> ni recibe el filtro global por la institución del contexto (decisión de la persona
/// responsable al implementar T034). La columna de la base de datos sí se llama <c>institucion_id</c>.
/// </remarks>
public class ClaveInstitucion
{
    /// <summary>Institución a la que pertenecen las claves; parte de la clave primaria.</summary>
    public Guid InstitucionPropietariaId { get; set; }

    /// <summary>Número de versión desde 1; parte de la clave primaria.</summary>
    public int Version { get; set; }

    /// <summary>Verdadera en exactamente una versión por institución; los datos nuevos se cifran con ella.</summary>
    public bool EsActiva { get; set; }

    /// <summary>Clave de datos AES-256 envuelta con la clave maestra.</summary>
    public byte[] DekEnvuelta { get; set; } = [];

    /// <summary>Clave HMAC de los índices ciegos, envuelta con la clave maestra.</summary>
    public byte[] ClaveIndiceEnvuelta { get; set; } = [];

    public DateTimeOffset CreadaEn { get; set; }

    /// <summary>Instante en que la versión dejó de ser la activa; nulo mientras lo sea.</summary>
    public DateTimeOffset? RetiradaEn { get; set; }
}
