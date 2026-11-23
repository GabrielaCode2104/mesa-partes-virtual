namespace MesaPartes.Domain.Instituciones;

/// <summary>
/// Institución educativa registrada en la plataforma (FR-001, FR-003). Por ahora es un contenedor de datos con las
/// propiedades de <c>data-model.md</c> (T033); T077 la enriquece con las reglas de <c>Subdominio</c>,
/// <c>ColorInstitucional</c> y <c>Logotipo</c>. Es una entidad de plataforma: no pertenece a una institución y por eso
/// no tiene filtro global por institución.
/// </summary>
public class Institucion
{
    /// <summary>La institución usa el TUPA (instituciones públicas).</summary>
    public const string TipoPublica = "publica";

    /// <summary>La institución usa su tarifario (instituciones privadas).</summary>
    public const string TipoPrivada = "privada";

    public const string EstadoActiva = "activa";

    public const string EstadoDesactivada = "desactivada";

    public Guid Id { get; set; }

    /// <summary>De 3 a 150 caracteres; solo lo cambia el superadministrador.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary><see cref="TipoPublica"/> o <see cref="TipoPrivada"/>.</summary>
    public string Tipo { get; set; } = string.Empty;

    /// <summary>Único globalmente y fijo tras el registro (FR-002, FR-042 diferido).</summary>
    public string Subdominio { get; set; } = string.Empty;

    /// <summary><see cref="EstadoActiva"/> o <see cref="EstadoDesactivada"/> (FR-003, FR-005).</summary>
    public string Estado { get; set; } = EstadoActiva;

    /// <summary>Clave del logotipo en R2; PNG, JPEG o WebP de hasta 1 MB, sin SVG (R-09, P024).</summary>
    public string? LogotipoClave { get; set; }

    /// <summary>Hexadecimal <c>#RRGGBB</c> con contraste mínimo de 4,5:1 frente a <c>#F3EBDD</c> (FR-006).</summary>
    public string ColorInstitucional { get; set; } = string.Empty;

    public DateTimeOffset CreadaEn { get; set; }

    public DateTimeOffset ActualizadaEn { get; set; }
}
