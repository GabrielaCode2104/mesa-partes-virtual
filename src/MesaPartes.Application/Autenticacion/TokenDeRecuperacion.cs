using System.Buffers.Text;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MesaPartes.Application.Autenticacion;

/// <summary>Partes de un token de recuperación de contraseña ya leído (T112, FR-019).</summary>
public sealed record PartesDelToken(Guid UsuarioId, DateTimeOffset Vence, string Firma);

/// <summary>
/// Token del enlace de recuperación de contraseña (T112, FR-019, P072): <c>{usuario}.{vencimiento}.{firma}</c> en base64url.
/// La firma (HMAC por institución sobre el usuario, el vencimiento y el sello de seguridad) la calcula Infrastructure; aquí solo
/// se arma, se lee y se decide la vigencia. Es de un solo uso porque al cambiar la contraseña cambia el sello y la firma ya no coincide.
/// </summary>
public static partial class TokenDeRecuperacion
{
    /// <summary>Texto que se firma: el usuario y el vencimiento (el sello de seguridad lo agrega quien firma).</summary>
    public static string TextoAFirmar(Guid usuarioId, DateTimeOffset vence)
        => string.Create(CultureInfo.InvariantCulture, $"recuperacion-contrasena|{usuarioId:N}|{vence.ToUnixTimeSeconds()}");

    public static string Armar(Guid usuarioId, DateTimeOffset vence, string firma)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(firma);
        var texto = string.Create(CultureInfo.InvariantCulture, $"{usuarioId:N}.{vence.ToUnixTimeSeconds()}.{firma}");
        return Base64Url.EncodeToString(Encoding.UTF8.GetBytes(texto));
    }

    /// <summary>Lee el token; devuelve <c>null</c> si no tiene la forma esperada.</summary>
    public static PartesDelToken? Leer(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 512 || !FormatoDelToken().IsMatch(token))
        {
            return null;
        }

        string texto;
        try
        {
            texto = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(token));
        }
        catch (FormatException)
        {
            return null;
        }

        var partes = texto.Split('.');
        if (partes.Length != 3
            || !Guid.TryParseExact(partes[0], "N", out var usuarioId)
            || !long.TryParse(partes[1], NumberStyles.None, CultureInfo.InvariantCulture, out var segundos)
            || !FormatoDeLaFirma().IsMatch(partes[2]))
        {
            return null;
        }

        try
        {
            return new PartesDelToken(usuarioId, DateTimeOffset.FromUnixTimeSeconds(segundos), partes[2]);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>Vigente hasta el instante de vencimiento (incluido); el vencimiento es la emisión más la vigencia configurada.</summary>
    public static bool EstaVigente(DateTimeOffset vence, DateTimeOffset ahora) => ahora <= vence;

    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex FormatoDelToken();

    [GeneratedRegex("^[A-Za-z0-9_-]{1,128}$")]
    private static partial Regex FormatoDeLaFirma();
}
