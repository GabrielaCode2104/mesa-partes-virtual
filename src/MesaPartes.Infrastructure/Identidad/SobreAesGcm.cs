using System.Buffers.Binary;
using System.Security.Cryptography;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Cifrado autenticado AES-256-GCM (R-05). Formato: formato (1 byte) | versión de la clave (4 bytes) | nonce (12)
/// | texto cifrado | etiqueta (16). Los datos asociados autenticados (AAD) atan el valor a su institución, tabla,
/// columna y fila: copiado a otro lugar no descifra.
/// </summary>
public static class SobreAesGcm
{
    private const byte VersionDeFormato = 1;
    private const int TamanoVersionDeClave = 4;
    private const int TamanoNonce = 12;
    private const int TamanoEtiqueta = 16;
    private const int Encabezado = 1 + TamanoVersionDeClave + TamanoNonce;

    public static byte[] Cifrar(byte[] clave, int versionDeClave, ReadOnlySpan<byte> texto, ReadOnlySpan<byte> datosAsociados)
    {
        var resultado = new byte[Encabezado + texto.Length + TamanoEtiqueta];
        resultado[0] = VersionDeFormato;
        BinaryPrimitives.WriteInt32BigEndian(resultado.AsSpan(1, TamanoVersionDeClave), versionDeClave);
        var nonce = resultado.AsSpan(1 + TamanoVersionDeClave, TamanoNonce);
        RandomNumberGenerator.Fill(nonce);
        var cifrado = resultado.AsSpan(Encabezado, texto.Length);
        var etiqueta = resultado.AsSpan(Encabezado + texto.Length, TamanoEtiqueta);

        using var aes = new AesGcm(clave, TamanoEtiqueta);
        aes.Encrypt(nonce, texto, cifrado, etiqueta, datosAsociados);
        return resultado;
    }

    /// <summary>Versión de la clave con la que se cifró el sobre (se lee antes de descifrar).</summary>
    public static int LeerVersionDeClave(ReadOnlySpan<byte> sobre)
    {
        ValidarFormato(sobre);
        return BinaryPrimitives.ReadInt32BigEndian(sobre.Slice(1, TamanoVersionDeClave));
    }

    public static byte[] Descifrar(byte[] clave, ReadOnlySpan<byte> sobre, ReadOnlySpan<byte> datosAsociados)
    {
        ValidarFormato(sobre);

        var largoTexto = sobre.Length - Encabezado - TamanoEtiqueta;
        var nonce = sobre.Slice(1 + TamanoVersionDeClave, TamanoNonce);
        var cifrado = sobre.Slice(Encabezado, largoTexto);
        var etiqueta = sobre.Slice(Encabezado + largoTexto, TamanoEtiqueta);

        var texto = new byte[largoTexto];
        using var aes = new AesGcm(clave, TamanoEtiqueta);
        aes.Decrypt(nonce, cifrado, etiqueta, texto, datosAsociados);
        return texto;
    }

    private static void ValidarFormato(ReadOnlySpan<byte> sobre)
    {
        if (sobre.Length < Encabezado + TamanoEtiqueta || sobre[0] != VersionDeFormato)
        {
            throw new CryptographicException("El valor cifrado tiene un formato no válido.");
        }
    }
}
