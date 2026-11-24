using System.Security.Cryptography;
using System.Text;
using MesaPartes.Application.Puertos;

namespace MesaPartes.Infrastructure.Cifrado;

/// <summary>
/// Adaptador falso de <see cref="IBovedaDeClaves"/> para desarrollo y pruebas (T047): envuelve con AES-256-GCM y una clave
/// local de 256 bits, sin acceso a Azure. Permite ejercer en el equipo el mismo camino que Key Vault (semilla de plataforma
/// desenvuelta al arrancar y claves con datos asociados). <b>Nunca se usa fuera de desarrollo</b>:
/// <see cref="SeleccionDeProveedorDeClaves"/> lo rechaza en producción.
/// </summary>
public sealed class BovedaDeClavesFalsa : IBovedaDeClaves
{
    private const int TamanoDeClave = 32;
    private const int TamanoDeNonce = 12;
    private const int TamanoDeEtiqueta = 16;

    private readonly byte[] _clave;

    /// <param name="claveDeLaBoveda">Clave de 256 bits que hace de KEK de la bóveda falsa.</param>
    public BovedaDeClavesFalsa(byte[] claveDeLaBoveda)
    {
        ArgumentNullException.ThrowIfNull(claveDeLaBoveda);
        if (claveDeLaBoveda.Length != TamanoDeClave)
        {
            throw new ArgumentException($"La clave de la bóveda falsa debe tener {TamanoDeClave} bytes (256 bits).", nameof(claveDeLaBoveda));
        }

        _clave = (byte[])claveDeLaBoveda.Clone();
    }

    public byte[] Envolver(byte[] clave)
    {
        ArgumentNullException.ThrowIfNull(clave);

        var resultado = new byte[TamanoDeNonce + TamanoDeEtiqueta + clave.Length];
        var nonce = resultado.AsSpan(0, TamanoDeNonce);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_clave, TamanoDeEtiqueta);
        aes.Encrypt(nonce, clave, resultado.AsSpan(TamanoDeNonce + TamanoDeEtiqueta), resultado.AsSpan(TamanoDeNonce, TamanoDeEtiqueta));
        return resultado;
    }

    public byte[] Desenvolver(byte[] envuelta)
    {
        ArgumentNullException.ThrowIfNull(envuelta);
        if (envuelta.Length < TamanoDeNonce + TamanoDeEtiqueta)
        {
            throw new CryptographicException("La clave envuelta es demasiado corta.");
        }

        var clave = new byte[envuelta.Length - TamanoDeNonce - TamanoDeEtiqueta];
        using var aes = new AesGcm(_clave, TamanoDeEtiqueta);
        aes.Decrypt(
            envuelta.AsSpan(0, TamanoDeNonce),
            envuelta.AsSpan(TamanoDeNonce + TamanoDeEtiqueta),
            envuelta.AsSpan(TamanoDeNonce, TamanoDeEtiqueta),
            clave);
        return clave;
    }

    /// <summary>
    /// Semilla de plataforma de desarrollo: se deriva de la clave de la bóveda falsa, de modo que es estable entre
    /// arranques (los datos de plataforma de desarrollo siguen siendo legibles) sin guardar nada más.
    /// </summary>
    public byte[] SemillaDeDesarrollo()
        => HKDF.DeriveKey(
            HashAlgorithmName.SHA256, _clave, ProveedorDeClavesKeyVault.TamanoDeSemilla, salt: [],
            info: Encoding.UTF8.GetBytes("mesapartes|boveda-falsa|semilla"));

    /// <summary>La semilla de desarrollo envuelta con esta bóveda, como la entregaría el secreto <c>plataforma-semilla-envuelta</c>.</summary>
    public byte[] SemillaEnvueltaDeDesarrollo() => Envolver(SemillaDeDesarrollo());
}
