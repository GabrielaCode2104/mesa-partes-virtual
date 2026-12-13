using System.Security.Cryptography;
using Azure.Core;
using Azure.Identity;
using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Cifrado;
using Microsoft.Extensions.Configuration;

namespace MesaPartes.Application.Tests.Cifrado;

/// <summary>
/// T047 (R-05, principio III): la selección del proveedor de la clave maestra falla cerrada. Fuera de desarrollo solo vale
/// Key Vault; si falta su configuración la aplicación no arranca y nunca se usa la clave local ni la bóveda falsa. Los
/// mensajes nombran la configuración, no su valor.
/// </summary>
public class SeleccionDeProveedorDeClavesTests
{
    private static readonly byte[] ClaveLocal = RandomNumberGenerator.GetBytes(32);
    private static readonly string ClaveLocalBase64 = Convert.ToBase64String(ClaveLocal);
    private const string UriDeLaKek = "https://kv-ejemplo.vault.azure.net/keys/kek-mesapartes";

    private static IConfiguration Configuracion(params (string Clave, string Valor)[] valores)
        => new ConfigurationBuilder().AddInMemoryCollection(valores.ToDictionary(v => v.Clave, v => (string?)v.Valor)).Build();

    private static (string, string) Proveedor(string valor) => (SeleccionDeProveedorDeClaves.ConfiguracionDelProveedor, valor);

    private static (string, string) Maestra => ("Cifrado:ClaveMaestraLocal", ClaveLocalBase64);

    private static (string, string) Uri => (SeleccionDeProveedorDeClaves.ConfiguracionDeLaUriDeLaClave, UriDeLaKek);

    private static (string, string) Semilla(byte[] envuelta)
        => (SeleccionDeProveedorDeClaves.ConfiguracionDeLaSemilla, Convert.ToBase64String(envuelta));

    // ---------- Desarrollo ----------

    [Fact]
    public void En_desarrollo_sin_proveedor_se_usa_la_clave_maestra_local()
    {
        var envoltura = SeleccionDeProveedorDeClaves.Crear(Configuracion(Maestra), esDesarrollo: true);

        Assert.IsType<EnvolturaLocalDeClaveMaestra>(envoltura);
        Assert.Equal(
            new EnvolturaLocalDeClaveMaestra(ClaveLocal).ClaveDePlataforma("datos"),
            envoltura.ClaveDePlataforma("datos"));
    }

    [Fact]
    public void En_desarrollo_la_boveda_falsa_usa_la_semilla_de_desarrollo_y_hace_el_camino_de_Key_Vault()
    {
        var envoltura = SeleccionDeProveedorDeClaves.Crear(
            Configuracion(Proveedor("KeyVaultFalso"), Maestra), esDesarrollo: true);

        Assert.IsType<ProveedorDeClavesKeyVault>(envoltura);
        var semillaDeDesarrollo = new BovedaDeClavesFalsa(ClaveLocal).SemillaDeDesarrollo();
        Assert.Equal(new EnvolturaLocalDeClaveMaestra(semillaDeDesarrollo).ClaveDePlataforma("indice"), envoltura.ClaveDePlataforma("indice"));

        // Las claves envueltas llevan los datos asociados.
        var clave = RandomNumberGenerator.GetBytes(32);
        Assert.Equal(clave, envoltura.Desenvolver(envoltura.Envolver(clave, [1]), [1]));
        Assert.ThrowsAny<CryptographicException>(() => envoltura.Desenvolver(envoltura.Envolver(clave, [1]), [2]));
    }

    [Fact]
    public void En_desarrollo_la_boveda_falsa_acepta_una_semilla_envuelta_configurada()
    {
        var boveda = new BovedaDeClavesFalsa(ClaveLocal);
        var semilla = RandomNumberGenerator.GetBytes(32);

        var envoltura = SeleccionDeProveedorDeClaves.Crear(
            Configuracion(Proveedor("KeyVaultFalso"), Maestra, Semilla(boveda.Envolver(semilla))), esDesarrollo: true);

        Assert.Equal(new EnvolturaLocalDeClaveMaestra(semilla).ClaveDePlataforma("datos"), envoltura.ClaveDePlataforma("datos"));
    }

    [Theory]
    [InlineData("KeyVaultFalso")]
    [InlineData("Local")]
    public void En_desarrollo_sin_clave_maestra_no_arranca_y_el_mensaje_no_revela_valores(string proveedor)
    {
        var excepcion = Assert.Throws<InvalidOperationException>(
            () => SeleccionDeProveedorDeClaves.Crear(Configuracion(Proveedor(proveedor)), esDesarrollo: true));

        Assert.Contains("Cifrado:ClaveMaestraLocal", excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void En_desarrollo_la_boveda_falsa_rechaza_una_clave_local_que_no_es_de_256_bits()
    {
        var corta = (SeleccionDeProveedorDeClaves.ConfiguracionDelProveedor, "KeyVaultFalso");
        var excepcion = Assert.Throws<InvalidOperationException>(() => SeleccionDeProveedorDeClaves.Crear(
            Configuracion(corta, ("Cifrado:ClaveMaestraLocal", Convert.ToBase64String(new byte[16]))), esDesarrollo: true));

        Assert.Contains("256 bits", excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Un_proveedor_desconocido_se_rechaza_en_cualquier_entorno()
    {
        foreach (var esDesarrollo in new[] { true, false })
        {
            var excepcion = Assert.Throws<InvalidOperationException>(
                () => SeleccionDeProveedorDeClaves.Crear(Configuracion(Proveedor("Otro"), Maestra), esDesarrollo));

            Assert.Contains("Cifrado:Proveedor", excepcion.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("Otro", excepcion.Message, StringComparison.Ordinal);
        }
    }

    // ---------- Clave maestra en variable de entorno (T449, enmienda 24, R-227) ----------

    private static readonly byte[] ClaveDelEntorno = RandomNumberGenerator.GetBytes(32);
    private static readonly string ClaveDelEntornoBase64 = Convert.ToBase64String(ClaveDelEntorno);

    private static (string, string) ClaveMaestraDelEntorno(string valor) => ("Cifrado:ClaveMaestra", valor);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Con_VariableDeEntorno_elegida_se_usa_la_clave_de_Cifrado_ClaveMaestra_en_cualquier_entorno(bool esDesarrollo)
    {
        // La clave local de desarrollo también está presente: nunca se usa en su lugar.
        var envoltura = SeleccionDeProveedorDeClaves.Crear(
            Configuracion(Proveedor("VariableDeEntorno"), ClaveMaestraDelEntorno(ClaveDelEntornoBase64), Maestra), esDesarrollo);

        Assert.IsType<EnvolturaLocalDeClaveMaestra>(envoltura);
        Assert.Equal(
            new EnvolturaLocalDeClaveMaestra(ClaveDelEntorno).ClaveDePlataforma("datos"),
            envoltura.ClaveDePlataforma("datos"));
        Assert.NotEqual(
            new EnvolturaLocalDeClaveMaestra(ClaveLocal).ClaveDePlataforma("datos"),
            envoltura.ClaveDePlataforma("datos"));
    }

    [Fact]
    public void Con_VariableDeEntorno_las_claves_envueltas_llevan_los_datos_asociados()
    {
        var envoltura = SeleccionDeProveedorDeClaves.Crear(
            Configuracion(Proveedor("variabledeentorno"), ClaveMaestraDelEntorno(ClaveDelEntornoBase64)), esDesarrollo: false);
        var clave = RandomNumberGenerator.GetBytes(32);

        Assert.Equal(clave, envoltura.Desenvolver(envoltura.Envolver(clave, [7]), [7]));
        Assert.ThrowsAny<CryptographicException>(() => envoltura.Desenvolver(envoltura.Envolver(clave, [7]), [8]));
    }

    [Fact]
    public void Con_VariableDeEntorno_sin_la_clave_no_arranca_aunque_exista_la_clave_local()
    {
        var excepcion = Assert.Throws<InvalidOperationException>(
            () => SeleccionDeProveedorDeClaves.Crear(Configuracion(Proveedor("VariableDeEntorno"), Maestra), esDesarrollo: false));

        Assert.Contains("Cifrado:ClaveMaestra", excepcion.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("ClaveMaestraLocal", excepcion.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ClaveLocalBase64, excepcion.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA==")] // 128 bits
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")] // 264 bits: una de más tampoco vale
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")] // 384 bits
    [InlineData("esto no es base64 ***")]
    public void Con_VariableDeEntorno_una_clave_que_no_es_de_256_bits_se_rechaza_sin_mostrarla(string valor)
    {
        var excepcion = Assert.Throws<InvalidOperationException>(() => SeleccionDeProveedorDeClaves.Crear(
            Configuracion(Proveedor("VariableDeEntorno"), ClaveMaestraDelEntorno(valor)), esDesarrollo: false));

        Assert.Contains("Cifrado:ClaveMaestra", excepcion.Message, StringComparison.Ordinal);
        Assert.Contains("256 bits", excepcion.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(valor, excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void En_produccion_la_clave_del_entorno_sin_elegir_el_proveedor_no_reemplaza_a_Key_Vault()
    {
        // Falla cerrada: la variable presente no basta; sin Cifrado:Proveedor = VariableDeEntorno se exige Key Vault.
        var excepcion = Assert.Throws<InvalidOperationException>(() => SeleccionDeProveedorDeClaves.Crear(
            Configuracion(ClaveMaestraDelEntorno(ClaveDelEntornoBase64)), esDesarrollo: false));

        Assert.Contains(SeleccionDeProveedorDeClaves.ConfiguracionDeLaSemilla, excepcion.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ClaveDelEntornoBase64, excepcion.Message, StringComparison.Ordinal);
    }

    // ---------- Falla cerrada fuera de desarrollo ----------

    [Fact]
    public void En_produccion_sin_configuracion_de_Key_Vault_no_arranca_aunque_exista_la_clave_local()
    {
        // La clave local está presente y es válida: aun así no se usa nunca fuera de desarrollo.
        var excepcion = Assert.Throws<InvalidOperationException>(
            () => SeleccionDeProveedorDeClaves.Crear(Configuracion(Maestra), esDesarrollo: false));

        Assert.Contains(SeleccionDeProveedorDeClaves.ConfiguracionDeLaSemilla, excepcion.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ClaveLocalBase64, excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void En_produccion_sin_ninguna_configuracion_no_arranca()
    {
        Assert.Throws<InvalidOperationException>(() => SeleccionDeProveedorDeClaves.Crear(Configuracion(), esDesarrollo: false));
    }

    [Theory]
    [InlineData("Local")]
    [InlineData("KeyVaultFalso")]
    [InlineData("local")]
    public void En_produccion_el_proveedor_local_o_falso_se_rechaza(string proveedor)
    {
        var excepcion = Assert.Throws<InvalidOperationException>(
            () => SeleccionDeProveedorDeClaves.Crear(Configuracion(Proveedor(proveedor), Maestra), esDesarrollo: false));

        Assert.Contains("KeyVault", excepcion.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ClaveLocalBase64, excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void En_produccion_sin_la_URI_de_la_KEK_no_arranca()
    {
        var boveda = new BovedaDeClavesFalsa(ClaveLocal);

        var excepcion = Assert.Throws<InvalidOperationException>(() => SeleccionDeProveedorDeClaves.Crear(
            Configuracion(Semilla(boveda.SemillaEnvueltaDeDesarrollo())), esDesarrollo: false, FabricaQueNoDebeUsarse));

        Assert.Contains(SeleccionDeProveedorDeClaves.ConfiguracionDeLaUriDeLaClave, excepcion.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://kv-ejemplo.vault.azure.net/keys/kek")]
    [InlineData("no es una uri")]
    public void En_produccion_una_URI_que_no_es_https_se_rechaza(string uri)
    {
        var boveda = new BovedaDeClavesFalsa(ClaveLocal);

        var excepcion = Assert.Throws<InvalidOperationException>(() => SeleccionDeProveedorDeClaves.Crear(
            Configuracion((SeleccionDeProveedorDeClaves.ConfiguracionDeLaUriDeLaClave, uri), Semilla(boveda.SemillaEnvueltaDeDesarrollo())),
            esDesarrollo: false,
            FabricaQueNoDebeUsarse));

        Assert.Contains("https", excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void En_produccion_sin_la_semilla_envuelta_no_arranca()
    {
        var excepcion = Assert.Throws<InvalidOperationException>(
            () => SeleccionDeProveedorDeClaves.Crear(Configuracion(Uri), esDesarrollo: false, FabricaQueNoDebeUsarse));

        Assert.Contains(SeleccionDeProveedorDeClaves.ConfiguracionDeLaSemilla, excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void En_produccion_una_semilla_que_no_es_base64_se_rechaza_sin_mostrarla()
    {
        var excepcion = Assert.Throws<InvalidOperationException>(() => SeleccionDeProveedorDeClaves.Crear(
            Configuracion(Uri, (SeleccionDeProveedorDeClaves.ConfiguracionDeLaSemilla, "esto no es base64 ***")),
            esDesarrollo: false,
            FabricaQueNoDebeUsarse));

        Assert.Contains("base64", excepcion.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("esto no es base64", excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void En_produccion_una_semilla_corrupta_o_de_otra_KEK_impide_el_arranque()
    {
        var boveda = new BovedaDeClavesFalsa(ClaveLocal);
        var corrupta = boveda.SemillaEnvueltaDeDesarrollo();
        corrupta[^1] ^= 0x01;
        var deOtraKek = new BovedaDeClavesFalsa(RandomNumberGenerator.GetBytes(32)).SemillaEnvueltaDeDesarrollo();

        Assert.ThrowsAny<CryptographicException>(() => SeleccionDeProveedorDeClaves.Crear(
            Configuracion(Uri, Semilla(corrupta)), esDesarrollo: false, (_, _) => boveda));
        Assert.ThrowsAny<CryptographicException>(() => SeleccionDeProveedorDeClaves.Crear(
            Configuracion(Uri, Semilla(deOtraKek)), esDesarrollo: false, (_, _) => boveda));
    }

    [Fact]
    public void En_produccion_con_Key_Vault_configurado_se_crea_la_boveda_con_la_URI_y_se_desenvuelve_la_semilla()
    {
        var boveda = new BovedaDeClavesFalsa(ClaveLocal);
        var semilla = RandomNumberGenerator.GetBytes(32);
        Uri? recibida = null;

        var envoltura = SeleccionDeProveedorDeClaves.Crear(
            Configuracion(Uri, Semilla(boveda.Envolver(semilla)), Maestra),
            esDesarrollo: false,
            (uri, _) =>
            {
                recibida = uri;
                return boveda;
            });

        Assert.Equal(new System.Uri(UriDeLaKek), recibida);
        Assert.IsType<ProveedorDeClavesKeyVault>(envoltura);
        Assert.Equal(new EnvolturaLocalDeClaveMaestra(semilla).ClaveDePlataforma("datos"), envoltura.ClaveDePlataforma("datos"));
    }

    // ---------- Credencial de Azure por entorno ----------

    [Fact]
    public void En_produccion_la_boveda_se_crea_con_la_identidad_administrada_y_nunca_con_DefaultAzureCredential()
    {
        var boveda = new BovedaDeClavesFalsa(ClaveLocal);
        TokenCredential? elegida = null;

        SeleccionDeProveedorDeClaves.Crear(
            Configuracion(Uri, Semilla(boveda.SemillaEnvueltaDeDesarrollo())),
            esDesarrollo: false,
            (_, credencial) =>
            {
                elegida = credencial;
                return boveda;
            });

        Assert.IsType<ManagedIdentityCredential>(elegida);
        Assert.IsNotType<DefaultAzureCredential>(elegida);
    }

    [Fact]
    public void En_desarrollo_con_Key_Vault_real_la_credencial_es_DefaultAzureCredential()
    {
        var boveda = new BovedaDeClavesFalsa(ClaveLocal);
        TokenCredential? elegida = null;

        SeleccionDeProveedorDeClaves.Crear(
            Configuracion(Proveedor("KeyVault"), Uri, Semilla(boveda.SemillaEnvueltaDeDesarrollo())),
            esDesarrollo: true,
            (_, credencial) =>
            {
                elegida = credencial;
                return boveda;
            });

        Assert.IsType<DefaultAzureCredential>(elegida);
    }

    [Fact]
    public void La_credencial_se_elige_por_entorno()
    {
        Assert.IsType<DefaultAzureCredential>(CredencialDeAzure.Elegir(esDesarrollo: true));
        Assert.IsType<ManagedIdentityCredential>(CredencialDeAzure.Elegir(esDesarrollo: false));
    }

    private static IBovedaDeClaves FabricaQueNoDebeUsarse(Uri uri, TokenCredential credencial)
        => throw new InvalidOperationException("No se debía llegar a crear la bóveda.");
}
