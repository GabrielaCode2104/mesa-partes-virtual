using System.Security.Cryptography;
using System.Text;

namespace MesaPartes.Infrastructure.Cifrado;

/// <summary>
/// Derivación de las claves de plataforma con HKDF-SHA256 (RFC 5869, R-05, P023): sal vacía y una etiqueta de contexto
/// distinta para cada propósito. Es la misma para la clave maestra local (desarrollo) y para la semilla de plataforma
/// desenvuelta de Key Vault (T047): con la misma entrada dan las mismas claves.
/// </summary>
internal static class DerivacionDeClavesDePlataforma
{
    public const int Tamano = 32;

    public static byte[] Derivar(byte[] entrada, string proposito)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        ArgumentException.ThrowIfNullOrWhiteSpace(proposito);
        return HKDF.DeriveKey(
            HashAlgorithmName.SHA256, entrada, Tamano, salt: [], info: Encoding.UTF8.GetBytes($"mesapartes|plataforma|{proposito}"));
    }
}
