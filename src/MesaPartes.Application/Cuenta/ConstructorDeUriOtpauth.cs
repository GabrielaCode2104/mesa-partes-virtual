namespace MesaPartes.Application.Cuenta;

/// <summary>
/// URI <c>otpauth://totp/…</c> del código QR del segundo factor (FR-023, T148, P063). La aplicación autenticadora muestra la
/// etiqueta «emisor:cuenta»: el emisor distingue la plataforma de cada institución («Mesa de Partes Virtual · &lt;subdominio&gt;» o
/// «Mesa de Partes Virtual · Plataforma») y la cuenta es el correo de la persona. El DNI nunca forma parte del URI.
/// </summary>
public static class ConstructorDeUriOtpauth
{
    private const string Marca = "Mesa de Partes Virtual";

    /// <summary>Emisor de la cuenta del superadministrador.</summary>
    public static string EmisorDePlataforma => $"{Marca} · Plataforma";

    /// <summary>Emisor de la cuenta de una institución: lleva su subdominio.</summary>
    public static string EmisorDeInstitucion(string subdominio)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subdominio);
        return $"{Marca} · {subdominio.Trim()}";
    }

    /// <summary>Arma el URI con el emisor y el correo codificados, de modo que ningún carácter especial rompa los parámetros.</summary>
    public static string Construir(string emisor, string correo, string clave, int digitos, int periodoEnSegundos)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(emisor);
        ArgumentException.ThrowIfNullOrWhiteSpace(correo);
        ArgumentException.ThrowIfNullOrWhiteSpace(clave);

        var emisorCodificado = Uri.EscapeDataString(emisor.Trim());
        var cuentaCodificada = Uri.EscapeDataString(correo.Trim());
        return $"otpauth://totp/{emisorCodificado}:{cuentaCodificada}?secret={clave}&issuer={emisorCodificado}&algorithm=SHA1&digits={digitos}&period={periodoEnSegundos}";
    }
}
