using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Pagos;

/// <summary>
/// Credenciales de Mercado Pago de una institución (FR-223, R-203; data-model.md <c>credenciales_pago.*</c>): una fila por
/// institución. El token y el secreto del webhook llegan en claro en <see cref="AccessTokenEnClaro"/> y
/// <see cref="WebhookSecretEnClaro"/> (sin mapear) y se guardan cifrados con el sobre de la institución; nunca se devuelven. Solo
/// <see cref="TokenFin"/> (los últimos 4 caracteres) se muestra.
/// </summary>
public sealed class CredencialesDePago : IPerteneceAInstitucion
{
    private const int LargoMinimoDelToken = 8;

    /// <summary>Identificador de la fila (el cifrado de columnas lo usa como dato asociado); hay una sola fila por institución.</summary>
    public Guid Id { get; set; }

    public Guid InstitucionId { get; set; }

    /// <summary><c>prueba</c> o <c>produccion</c>.</summary>
    public string Modo { get; set; } = ModoDePago.Prueba;

    /// <summary>Token de acceso cifrado.</summary>
    public byte[] AccessToken { get; set; } = [];

    /// <summary>Secreto del webhook cifrado.</summary>
    public byte[] WebhookSecret { get; set; } = [];

    /// <summary>Token en claro; no se guarda así.</summary>
    public string? AccessTokenEnClaro { get; set; }

    /// <summary>Secreto del webhook en claro; no se guarda así.</summary>
    public string? WebhookSecretEnClaro { get; set; }

    public string TokenFin { get; set; } = string.Empty;

    public DateTimeOffset VerificadoEn { get; set; }

    public Guid ActualizadoPor { get; set; }

    public DateTimeOffset ActualizadoEn { get; set; }

    /// <summary>Error: <c>credenciales_pago_invalidas</c> si falta un valor, el token es demasiado corto o el modo no es real.</summary>
    public static Resultado<CredencialesDePago> Crear(
        Guid institucionId, string modo, string accessToken, string webhookSecret, Guid actorId, DateTimeOffset ahora)
    {
        var token = accessToken?.Trim() ?? string.Empty;
        var secreto = webhookSecret?.Trim() ?? string.Empty;
        if (token.Length < LargoMinimoDelToken || secreto.Length == 0 || modo is not (ModoDePago.Prueba or ModoDePago.Produccion))
        {
            return Resultado.Fallo<CredencialesDePago>(ErrorDeDominio.Validacion(
                "credenciales_pago_invalidas", "Las credenciales de Mercado Pago no son válidas."));
        }

        return Resultado.Exito(new CredencialesDePago
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = institucionId,
            Modo = modo,
            AccessTokenEnClaro = token,
            WebhookSecretEnClaro = secreto,
            TokenFin = token[^4..],
            VerificadoEn = ahora,
            ActualizadoPor = actorId,
            ActualizadoEn = ahora,
        });
    }

    /// <summary>Nunca muestra el token ni el secreto.</summary>
    public override string ToString() => $"CredencialesDePago(modo={Modo}, token=····{TokenFin})";
}
