using Azure.Core;
using Azure.Identity;
using Azure.Security.KeyVault.Keys.Cryptography;
using MesaPartes.Application.Puertos;

namespace MesaPartes.Infrastructure.Cifrado;

/// <summary>
/// Adaptador real de <see cref="IBovedaDeClaves"/> con el SDK de Azure Key Vault (T047, R-05): la KEK es una clave RSA del
/// vault (<c>kek-mesapartes</c>, T046) y las claves se envuelven y desenvuelven con <c>wrapKey</c> y <c>unwrapKey</c>
/// (RSA-OAEP-256); la KEK nunca sale del vault. La autenticación usa <see cref="DefaultAzureCredential"/>: la identidad
/// administrada del backend en Azure (roles <i>Key Vault Crypto User</i>, T138) y, en el equipo de desarrollo, la sesión de
/// <c>az login</c> o de Visual Studio.
/// </summary>
/// <remarks>
/// Todavía no se ha probado contra Azure (T046 está pendiente): las pruebas usan un cliente de claves simulado que cumple
/// el mismo contrato. Sí se puede crear sin red: el cliente no se conecta hasta la primera operación.
/// </remarks>
public sealed class BovedaDeClavesKeyVault(CryptographyClient cliente) : IBovedaDeClaves
{
    /// <summary>Algoritmo con el que se envuelven las claves; admite el RSA de 3072 bits de la KEK de T046.</summary>
    public static readonly KeyWrapAlgorithm Algoritmo = KeyWrapAlgorithm.RsaOaep256;

    /// <param name="identificadorDeLaClave">URI de la KEK, por ejemplo <c>https://kv-…vault.azure.net/keys/kek-mesapartes</c>.</param>
    /// <param name="credencial">Credencial de Azure; si es nula, <see cref="DefaultAzureCredential"/>.</param>
    public static BovedaDeClavesKeyVault Crear(Uri identificadorDeLaClave, TokenCredential? credencial = null)
    {
        ArgumentNullException.ThrowIfNull(identificadorDeLaClave);
        return new BovedaDeClavesKeyVault(new CryptographyClient(identificadorDeLaClave, credencial ?? new DefaultAzureCredential()));
    }

    public byte[] Envolver(byte[] clave)
    {
        ArgumentNullException.ThrowIfNull(clave);
        return cliente.WrapKey(Algoritmo, clave).EncryptedKey;
    }

    public byte[] Desenvolver(byte[] envuelta)
    {
        ArgumentNullException.ThrowIfNull(envuelta);
        return cliente.UnwrapKey(Algoritmo, envuelta).Key;
    }
}
