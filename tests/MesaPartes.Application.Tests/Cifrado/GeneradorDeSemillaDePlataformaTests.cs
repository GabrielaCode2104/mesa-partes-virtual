using System.Security.Cryptography;
using Azure;
using Azure.Core;
using Azure.Identity;
using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Cifrado;
using Microsoft.Extensions.Configuration;

namespace MesaPartes.Application.Tests.Cifrado;

/// <summary>
/// T047 (P039): el modo de línea de comandos que genera la semilla de plataforma envuelta. Con la bóveda falsa (sin Azure):
/// imprime solo la semilla envuelta, verificada, y nada más en la salida estándar; si falla, no imprime nada y devuelve 1.
/// </summary>
public class GeneradorDeSemillaDePlataformaTests
{
    private const string UriDeLaKek = "https://kv-ejemplo.vault.azure.net/keys/kek-mesapartes";

    private static readonly BovedaDeClavesFalsa Boveda = new(RandomNumberGenerator.GetBytes(32));

    private static IConfiguration Configuracion(string? uri = UriDeLaKek)
        => new ConfigurationBuilder()
            .AddInMemoryCollection(uri is null ? [] : [new(SeleccionDeProveedorDeClaves.ConfiguracionDeLaUriDeLaClave, uri)])
            .Build();

    private static (int Codigo, string Salida, string Error) Ejecutar(
        IConfiguration configuracion, bool esDesarrollo, Func<Uri, TokenCredential, IBovedaDeClaves> fabrica)
    {
        using var salida = new StringWriter();
        using var error = new StringWriter();
        var codigo = GeneradorDeSemillaDePlataforma.Ejecutar(configuracion, esDesarrollo, salida, error, fabrica);
        return (codigo, salida.ToString(), error.ToString());
    }

    // ---------- Éxito ----------

    [Fact]
    public void Imprime_solo_la_semilla_envuelta_y_se_desenvuelve_con_la_misma_KEK()
    {
        var (codigo, salida, error) = Ejecutar(Configuracion(), esDesarrollo: true, (_, _) => Boveda);

        Assert.Equal(0, codigo);
        var lineas = salida.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var envuelta = Assert.Single(lineas);
        Assert.Equal(32, Boveda.Desenvolver(Convert.FromBase64String(envuelta)).Length);
        Assert.NotNull(new ProveedorDeClavesKeyVault(Boveda, Convert.FromBase64String(envuelta)).ClaveDePlataforma("datos"));

        // Las instrucciones van por la salida de errores, para poder guardar la salida estándar tal cual.
        Assert.Contains("az keyvault secret set", error, StringComparison.Ordinal);
        Assert.Contains(GeneradorDeSemillaDePlataforma.NombreDelSecreto, error, StringComparison.Ordinal);
        Assert.DoesNotContain(envuelta, error, StringComparison.Ordinal);
    }

    [Fact]
    public void Cada_ejecucion_genera_una_semilla_distinta()
    {
        var primera = Ejecutar(Configuracion(), esDesarrollo: true, (_, _) => Boveda).Salida;
        var segunda = Ejecutar(Configuracion(), esDesarrollo: true, (_, _) => Boveda).Salida;

        Assert.NotEqual(primera, segunda);
    }

    [Fact]
    public void Crea_la_boveda_con_la_URI_configurada_y_la_credencial_del_entorno()
    {
        Uri? uri = null;
        TokenCredential? credencial = null;

        Ejecutar(Configuracion(), esDesarrollo: true, (u, c) => { uri = u; credencial = c; return Boveda; });
        Assert.Equal(new Uri(UriDeLaKek), uri);
        Assert.IsType<DefaultAzureCredential>(credencial);

        Ejecutar(Configuracion(), esDesarrollo: false, (_, c) => { credencial = c; return Boveda; });
        Assert.IsType<ManagedIdentityCredential>(credencial);
    }

    // ---------- Fallos: nunca se imprime una semilla ----------

    [Fact]
    public void Sin_la_URI_de_la_KEK_falla_con_el_nombre_de_la_configuracion_y_sin_salida()
    {
        var (codigo, salida, error) = Ejecutar(
            Configuracion(uri: null), esDesarrollo: true, (_, _) => throw new InvalidOperationException("No se debía crear la bóveda."));

        Assert.Equal(1, codigo);
        Assert.Empty(salida);
        Assert.Contains(SeleccionDeProveedorDeClaves.ConfiguracionDeLaUriDeLaClave, error, StringComparison.Ordinal);
    }

    [Fact]
    public void Una_URI_que_no_es_https_se_rechaza()
    {
        var (codigo, salida, error) = Ejecutar(
            Configuracion("http://kv-ejemplo.vault.azure.net/keys/kek"), esDesarrollo: true, (_, _) => Boveda);

        Assert.Equal(1, codigo);
        Assert.Empty(salida);
        Assert.Contains("https", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Si_la_boveda_rechaza_la_operacion_falla_sin_imprimir_nada_y_orienta_a_quien_lo_ejecuta()
    {
        var (codigo, salida, error) = Ejecutar(
            Configuracion(), esDesarrollo: true, (_, _) => new BovedaQueFalla(new RequestFailedException(403, "Forbidden")));

        Assert.Equal(1, codigo);
        Assert.Empty(salida);
        Assert.Contains("az login", error, StringComparison.Ordinal);
        Assert.Contains("RequestFailedException", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(typeof(CryptographicException))]
    [InlineData(typeof(AuthenticationFailedException))]
    public void Otros_fallos_de_la_boveda_tampoco_imprimen_nada(Type tipo)
    {
        var excepcion = (Exception)Activator.CreateInstance(tipo, "fallo de prueba")!;

        var (codigo, salida, _) = Ejecutar(Configuracion(), esDesarrollo: true, (_, _) => new BovedaQueFalla(excepcion));

        Assert.Equal(1, codigo);
        Assert.Empty(salida);
    }

    [Fact]
    public void Si_la_semilla_envuelta_no_se_desenvuelve_con_256_bits_falla_sin_imprimirla()
    {
        // Una bóveda que envuelve bien pero desenvuelve otra cosa: la verificación previa a imprimir debe detectarlo.
        var (codigo, salida, error) = Ejecutar(Configuracion(), esDesarrollo: true, (_, _) => new BovedaQueDesenvuelveMal());

        Assert.Equal(1, codigo);
        Assert.Empty(salida);
        Assert.Contains("CryptographicException", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Rechaza_argumentos_nulos()
    {
        Assert.Throws<ArgumentNullException>(() => GeneradorDeSemillaDePlataforma.Ejecutar(null!, true, TextWriter.Null, TextWriter.Null));
        Assert.Throws<ArgumentNullException>(() => GeneradorDeSemillaDePlataforma.Ejecutar(Configuracion(), true, null!, TextWriter.Null));
        Assert.Throws<ArgumentNullException>(() => GeneradorDeSemillaDePlataforma.Ejecutar(Configuracion(), true, TextWriter.Null, null!));
    }

    private sealed class BovedaQueFalla(Exception excepcion) : IBovedaDeClaves
    {
        public byte[] Envolver(byte[] clave) => throw excepcion;

        public byte[] Desenvolver(byte[] envuelta) => throw excepcion;
    }

    private sealed class BovedaQueDesenvuelveMal : IBovedaDeClaves
    {
        public byte[] Envolver(byte[] clave) => clave;

        public byte[] Desenvolver(byte[] envuelta) => envuelta[..16];
    }
}
