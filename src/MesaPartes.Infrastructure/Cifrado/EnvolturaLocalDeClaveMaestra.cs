using System.Security.Cryptography;
using System.Text;
using MesaPartes.Application.Puertos;

namespace MesaPartes.Infrastructure.Cifrado;

/// <summary>
/// Clave maestra local de 256 bits para desarrollo y pruebas (R-05): sale de los User Secrets
/// (<c>Cifrado:ClaveMaestraLocal</c>, T044) o de una variable de entorno, nunca del código ni del repositorio.
/// Producción usa Azure Key Vault (T047) detrás del mismo puerto. Envuelve con AES-256-GCM ligando cada clave a sus
/// datos asociados, de modo que una clave envuelta de una institución no sirve para otra.
/// </summary>
public sealed class EnvolturaLocalDeClaveMaestra : IEnvolturaDeClaveMaestra
{
    public const string NombreDeLaConfiguracion = "Cifrado:ClaveMaestraLocal";

    private const int TamanoDeClave = 32;
    private readonly byte[] _claveMaestra;

    public EnvolturaLocalDeClaveMaestra(byte[] claveMaestra)
    {
        ArgumentNullException.ThrowIfNull(claveMaestra);
        if (claveMaestra.Length != TamanoDeClave)
        {
            throw new ArgumentException($"La clave maestra debe tener {TamanoDeClave} bytes (256 bits).", nameof(claveMaestra));
        }

        _claveMaestra = (byte[])claveMaestra.Clone();
    }

    /// <summary>
    /// Crea la envoltura desde el valor de configuración en base64. Si falta o es inválido lanza una excepción que
    /// nombra la configuración pero nunca incluye su valor.
    /// </summary>
    public static EnvolturaLocalDeClaveMaestra DesdeBase64(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            throw new InvalidOperationException($"Falta la configuración {NombreDeLaConfiguracion} (ver T044).");
        }

        var bytes = new byte[TamanoDeClave + 1];
        if (!Convert.TryFromBase64String(valor, bytes, out var escritos) || escritos != TamanoDeClave)
        {
            throw new InvalidOperationException(
                $"La configuración {NombreDeLaConfiguracion} debe ser una clave de 256 bits en base64.");
        }

        return new EnvolturaLocalDeClaveMaestra(bytes[..TamanoDeClave]);
    }

    public byte[] Envolver(byte[] clave, byte[] datosAsociados)
    {
        ArgumentNullException.ThrowIfNull(clave);
        ArgumentNullException.ThrowIfNull(datosAsociados);
        return SobreAesGcm.Cifrar(_claveMaestra, 0, clave, datosAsociados);
    }

    public byte[] Desenvolver(byte[] envuelta, byte[] datosAsociados)
    {
        ArgumentNullException.ThrowIfNull(envuelta);
        ArgumentNullException.ThrowIfNull(datosAsociados);
        return SobreAesGcm.Descifrar(_claveMaestra, envuelta, datosAsociados);
    }

    public byte[] ClaveDePlataforma(string proposito)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(proposito);
        return HKDF.DeriveKey(
            HashAlgorithmName.SHA256, _claveMaestra, TamanoDeClave, salt: [], info: Encoding.UTF8.GetBytes($"mesapartes|plataforma|{proposito}"));
    }
}
