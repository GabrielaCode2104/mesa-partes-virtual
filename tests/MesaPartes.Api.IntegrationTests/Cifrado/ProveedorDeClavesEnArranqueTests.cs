using System.Security.Cryptography;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Cifrado;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Api.IntegrationTests.Cifrado;

/// <summary>
/// T047 con la aplicación completa: la selección del proveedor de la clave maestra se hace por configuración y falla
/// cerrada. En desarrollo con la bóveda falsa la clave de plataforma sale de la semilla desenvuelta; en Production, sin la
/// configuración de Key Vault, la aplicación no arranca ni recurre nunca a la clave local, aunque esté presente. Ninguna
/// de estas pruebas llega a Azure.
/// </summary>
public sealed class ProveedorDeClavesEnArranqueTests
{
    private static readonly byte[] ClaveLocal = RandomNumberGenerator.GetBytes(32);
    private static readonly string ClaveLocalBase64 = Convert.ToBase64String(ClaveLocal);
    private static readonly string SecretoDeLaPrueba = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static WebApplicationFactory<Program> Fabrica(string entorno, params (string Clave, string Valor)[] adicionales)
    {
        var configuracion = new Dictionary<string, string>
        {
            // Lo mínimo para que el resto del arranque no falle antes ni después de la selección del proveedor.
            ["ConnectionStrings:Aplicacion"] = "Host=localhost;Database=prueba;Username=x;Password=x",
            ["ConnectionStrings:Cifrado"] = "Host=localhost;Database=prueba;Username=x;Password=x",
            ["Cifrado:ClaveMaestraLocal"] = ClaveLocalBase64,
            ["Auditoria:ClaveHuella"] = SecretoDeLaPrueba,
            ["Worker:SecretoOrigen"] = SecretoDeLaPrueba,
            ["Plataforma:DominioBase"] = "mpv.test",
        };
        foreach (var (clave, valor) in adicionales)
        {
            configuracion[clave] = valor;
        }

        return new WebApplicationFactory<Program>().WithWebHostBuilder(constructor =>
        {
            constructor.UseEnvironment(entorno);
            constructor.Aislar();
            foreach (var (clave, valor) in configuracion)
            {
                constructor.UseSetting(clave, valor);
            }
        });
    }

    // ---------- Desarrollo con la bóveda falsa ----------

    [Fact]
    public void En_desarrollo_con_la_boveda_falsa_la_clave_de_plataforma_sale_de_la_semilla_desenvuelta()
    {
        using var fabrica = Fabrica("Development", ("Cifrado:Proveedor", "KeyVaultFalso"));

        var envoltura = fabrica.Services.GetRequiredService<IEnvolturaDeClaveMaestra>();

        Assert.IsType<ProveedorDeClavesKeyVault>(envoltura);
        var semilla = new BovedaDeClavesFalsa(ClaveLocal).SemillaDeDesarrollo();
        foreach (var proposito in new[] { "datos", "indice" })
        {
            Assert.Equal(new EnvolturaLocalDeClaveMaestra(semilla).ClaveDePlataforma(proposito), envoltura.ClaveDePlataforma(proposito));
        }
    }

    [Fact]
    public void En_desarrollo_sin_proveedor_se_sigue_usando_la_clave_maestra_local()
    {
        using var fabrica = Fabrica("Development");

        var envoltura = fabrica.Services.GetRequiredService<IEnvolturaDeClaveMaestra>();

        Assert.IsType<EnvolturaLocalDeClaveMaestra>(envoltura);
        Assert.Equal(new EnvolturaLocalDeClaveMaestra(ClaveLocal).ClaveDePlataforma("datos"), envoltura.ClaveDePlataforma("datos"));
    }

    // ---------- Falla cerrada en Production ----------

    [Fact]
    public void En_Production_sin_la_configuracion_de_Key_Vault_la_aplicacion_no_arranca_aunque_exista_la_clave_local()
    {
        using var fabrica = Fabrica("Production");

        var mensajes = MensajesDeLaCadena(Assert.ThrowsAny<Exception>(() => fabrica.Services));

        Assert.Contains("Cifrado:SemillaDePlataformaEnvuelta", mensajes, StringComparison.Ordinal);
        AfirmarSinSecretos(mensajes);
    }

    [Theory]
    [InlineData("Local")]
    [InlineData("KeyVaultFalso")]
    public void En_Production_el_proveedor_local_o_falso_no_se_acepta(string proveedor)
    {
        using var fabrica = Fabrica("Production", ("Cifrado:Proveedor", proveedor));

        var mensajes = MensajesDeLaCadena(Assert.ThrowsAny<Exception>(() => fabrica.Services));

        Assert.Contains("KeyVault", mensajes, StringComparison.Ordinal);
        AfirmarSinSecretos(mensajes);
    }

    [Fact]
    public void En_Production_con_la_URI_pero_sin_la_semilla_envuelta_no_arranca()
    {
        using var fabrica = Fabrica(
            "Production", ("Cifrado:KeyVault:UriDeLaClave", "https://kv-ejemplo.vault.azure.net/keys/kek-mesapartes"));

        var mensajes = MensajesDeLaCadena(Assert.ThrowsAny<Exception>(() => fabrica.Services));

        Assert.Contains("Cifrado:SemillaDePlataformaEnvuelta", mensajes, StringComparison.Ordinal);
        AfirmarSinSecretos(mensajes);
    }

    [Fact]
    public void En_Staging_tambien_se_exige_Key_Vault()
    {
        using var fabrica = Fabrica("Staging");

        Assert.ThrowsAny<Exception>(() => fabrica.Services);
    }

    // ---------- Apoyo ----------

    private static string MensajesDeLaCadena(Exception excepcion)
    {
        var mensajes = new List<string>();
        for (var actual = excepcion; actual is not null; actual = actual.InnerException!)
        {
            mensajes.Add(actual.Message);
            if (actual.InnerException is null)
            {
                break;
            }
        }

        return string.Join(" | ", mensajes);
    }

    private static void AfirmarSinSecretos(string mensajes)
    {
        Assert.DoesNotContain(ClaveLocalBase64, mensajes, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretoDeLaPrueba, mensajes, StringComparison.Ordinal);
    }
}
