using System.Security.Cryptography;
using Azure.Security.KeyVault.Keys;
using Azure.Security.KeyVault.Keys.Cryptography;
using MesaPartes.Infrastructure.Cifrado;

namespace MesaPartes.Application.Tests.Cifrado;

/// <summary>
/// T047: el adaptador real de Key Vault frente a un cliente de claves simulado (RSA-OAEP-256 local). <b>No es una prueba
/// contra Azure</b> (T046 está pendiente): comprueba que el adaptador usa el algoritmo previsto, entrega y recibe los bytes
/// correctos y funciona con el proveedor de claves, y que se crea sin acceso a la red.
/// </summary>
public class BovedaDeClavesKeyVaultTests
{
    [Fact]
    public void Envuelve_y_desenvuelve_con_RSA_OAEP_256_y_devuelve_la_clave_original()
    {
        var cliente = new ClienteDeClavesSimulado();
        var boveda = new BovedaDeClavesKeyVault(cliente);
        var clave = RandomNumberGenerator.GetBytes(32);

        var envuelta = boveda.Envolver(clave);

        Assert.NotEqual(clave, envuelta);
        Assert.Equal(KeyWrapAlgorithm.RsaOaep256, cliente.UltimoAlgoritmo);
        Assert.Equal(clave, boveda.Desenvolver(envuelta));
        Assert.Equal(BovedaDeClavesKeyVault.Algoritmo, cliente.UltimoAlgoritmo);
    }

    [Fact]
    public void Rechaza_argumentos_nulos_y_una_clave_envuelta_alterada()
    {
        var boveda = new BovedaDeClavesKeyVault(new ClienteDeClavesSimulado());
        var envuelta = boveda.Envolver(RandomNumberGenerator.GetBytes(32));
        envuelta[0] ^= 0x01;

        Assert.Throws<ArgumentNullException>(() => boveda.Envolver(null!));
        Assert.Throws<ArgumentNullException>(() => boveda.Desenvolver(null!));
        Assert.ThrowsAny<CryptographicException>(() => boveda.Desenvolver(envuelta));
    }

    [Fact]
    public void Funciona_con_el_proveedor_de_claves_y_rechaza_una_semilla_corrupta()
    {
        var boveda = new BovedaDeClavesKeyVault(new ClienteDeClavesSimulado());
        var semillaEnvuelta = ProveedorDeClavesKeyVault.GenerarSemillaEnvuelta(boveda);
        var proveedor = new ProveedorDeClavesKeyVault(boveda, semillaEnvuelta);
        var clave = RandomNumberGenerator.GetBytes(32);

        Assert.Equal(clave, proveedor.Desenvolver(proveedor.Envolver(clave, [7, 8]), [7, 8]));
        Assert.Equal(32, proveedor.ClaveDePlataforma("datos").Length);

        var corrupta = (byte[])semillaEnvuelta.Clone();
        corrupta[^1] ^= 0x01;
        Assert.ThrowsAny<CryptographicException>(() => new ProveedorDeClavesKeyVault(boveda, corrupta));
    }

    [Fact]
    public void Se_crea_sin_acceso_a_la_red_desde_la_URI_de_la_KEK()
    {
        var uri = new Uri("https://kv-ejemplo.vault.azure.net/keys/kek-mesapartes");
        var credencial = CredencialDeAzure.Elegir(esDesarrollo: false);

        Assert.NotNull(BovedaDeClavesKeyVault.Crear(uri, credencial));
        Assert.Throws<ArgumentNullException>(() => BovedaDeClavesKeyVault.Crear(null!, credencial));
        Assert.Throws<ArgumentNullException>(() => BovedaDeClavesKeyVault.Crear(uri, null!));
    }

    /// <summary>Cliente de claves de Azure con una clave RSA local en lugar del vault (el SDK admite heredarlo para pruebas).</summary>
    private sealed class ClienteDeClavesSimulado : CryptographyClient
    {
        private const string IdentificadorDeLaClave = "https://kv-ejemplo.vault.azure.net/keys/kek-mesapartes/1";

        private readonly RSA _rsa = RSA.Create(2048);

        public KeyWrapAlgorithm? UltimoAlgoritmo { get; private set; }

        public override WrapResult WrapKey(KeyWrapAlgorithm algorithm, byte[] key, CancellationToken cancellationToken = default)
        {
            UltimoAlgoritmo = algorithm;
            return CryptographyModelFactory.WrapResult(IdentificadorDeLaClave, _rsa.Encrypt(key, RSAEncryptionPadding.OaepSHA256), algorithm);
        }

        public override UnwrapResult UnwrapKey(KeyWrapAlgorithm algorithm, byte[] encryptedKey, CancellationToken cancellationToken = default)
        {
            UltimoAlgoritmo = algorithm;
            return CryptographyModelFactory.UnwrapResult(IdentificadorDeLaClave, _rsa.Decrypt(encryptedKey, RSAEncryptionPadding.OaepSHA256), algorithm);
        }
    }
}
