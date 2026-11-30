namespace MesaPartes.Application.Autenticacion;

/// <summary>Partes de un token de recuperación de contraseña ya leído (T112, FR-019).</summary>
public sealed record PartesDelToken(Guid UsuarioId, DateTimeOffset Vence, string Firma);

/// <summary>
/// Token del enlace de recuperación de contraseña (T112, FR-019, P072): <c>{usuario}.{vencimiento}.{firma}</c> en base64url.
/// La firma (HMAC por institución sobre el usuario, el vencimiento y el sello de seguridad) la calcula Infrastructure; aquí solo
/// se arma, se lee y se decide la vigencia. Es de un solo uso porque al cambiar la contraseña cambia el sello y la firma ya no coincide.
/// </summary>
public static class TokenDeRecuperacion
{
    /// <summary>Texto que se firma: el usuario y el vencimiento (el sello de seguridad lo agrega quien firma).</summary>
    public static string TextoAFirmar(Guid usuarioId, DateTimeOffset vence)
        => throw new NotImplementedException();

    public static string Armar(Guid usuarioId, DateTimeOffset vence, string firma)
        => throw new NotImplementedException();

    /// <summary>Lee el token; devuelve <c>null</c> si no tiene la forma esperada o fue manipulado en su estructura.</summary>
    public static PartesDelToken? Leer(string? token)
        => throw new NotImplementedException();

    /// <summary>Vigente hasta el instante de vencimiento (incluido); el vencimiento es la emisión más la vigencia configurada.</summary>
    public static bool EstaVigente(DateTimeOffset vence, DateTimeOffset ahora)
        => throw new NotImplementedException();
}
