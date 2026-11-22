using System.Security.Cryptography;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Cifrado autenticado AES-256-GCM (R-05). Formato: versión (1 byte) | nonce (12) | texto cifrado | etiqueta (16).
/// Los datos asociados autenticados (AAD) atan el valor a su institución: copiado a otra no descifra.
/// </summary>
public static class SobreAesGcm
{
    private const byte VersionDeFormato = 1;
    private const int TamanoNonce = 12;
    private const int TamanoEtiqueta = 16;

    public static byte[] Cifrar(byte[] clave, ReadOnlySpan<byte> texto, ReadOnlySpan<byte> datosAsociados)
    {
        var resultado = new byte[1 + TamanoNonce + texto.Length + TamanoEtiqueta];
        resultado[0] = VersionDeFormato;
        var nonce = resultado.AsSpan(1, TamanoNonce);
        RandomNumberGenerator.Fill(nonce);
        var cifrado = resultado.AsSpan(1 + TamanoNonce, texto.Length);
        var etiqueta = resultado.AsSpan(1 + TamanoNonce + texto.Length, TamanoEtiqueta);

        using var aes = new AesGcm(clave, TamanoEtiqueta);
        aes.Encrypt(nonce, texto, cifrado, etiqueta, datosAsociados);
        return resultado;
    }

    public static byte[] Descifrar(byte[] clave, ReadOnlySpan<byte> sobre, ReadOnlySpan<byte> datosAsociados)
    {
        if (sobre.Length < 1 + TamanoNonce + TamanoEtiqueta || sobre[0] != VersionDeFormato)
        {
            throw new CryptographicException("El valor cifrado tiene un formato no válido.");
        }

        var largoTexto = sobre.Length - 1 - TamanoNonce - TamanoEtiqueta;
        var nonce = sobre.Slice(1, TamanoNonce);
        var cifrado = sobre.Slice(1 + TamanoNonce, largoTexto);
        var etiqueta = sobre.Slice(1 + TamanoNonce + largoTexto, TamanoEtiqueta);

        var texto = new byte[largoTexto];
        using var aes = new AesGcm(clave, TamanoEtiqueta);
        aes.Decrypt(nonce, cifrado, etiqueta, texto, datosAsociados);
        return texto;
    }
}
