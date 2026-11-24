using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Infrastructure.Cifrado;

namespace MesaPartes.Api.IntegrationTests.Cifrado;

/// <summary>
/// T047 (P039): el modo <c>--generar-semilla-de-plataforma</c> ejecutado como lo haría la persona responsable
/// (<c>dotnet MesaPartes.Api.dll …</c>), para comprobar el cableado de <c>Program.cs</c>: se atiende antes de registrar los
/// servicios, de modo que no exige base de datos ni el resto de la configuración, ni siquiera en Production, donde la
/// aplicación necesita justamente esa semilla para arrancar. Sin Azure: los casos fallan antes de usar la red.
/// </summary>
public sealed class ComandoDeSemillaTests
{
    [Fact]
    public async Task Sin_la_URI_de_la_KEK_el_comando_falla_con_su_mensaje_sin_pedir_nada_mas_ni_imprimir_una_semilla()
    {
        var resultado = await ProcesoDeLaApi.EjecutarAsync(GeneradorDeSemillaDePlataforma.Argumento, "Production");

        Assert.Equal(1, resultado.Codigo);
        Assert.Empty(resultado.Salida.Trim());
        Assert.Contains("Cifrado:KeyVault:UriDeLaClave", resultado.Error, StringComparison.Ordinal);

        // No llegó a registrar la aplicación: no se quejó de la base de datos, del secreto del Worker ni de la semilla.
        Assert.DoesNotContain("ConnectionStrings", resultado.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("Worker:SecretoOrigen", resultado.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("SemillaDePlataformaEnvuelta", resultado.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Una_URI_que_no_es_https_se_rechaza_antes_de_usar_la_red()
    {
        var resultado = await ProcesoDeLaApi.EjecutarAsync(
            GeneradorDeSemillaDePlataforma.Argumento,
            "Production",
            ("Cifrado__KeyVault__UriDeLaClave", "http://kv-ejemplo.vault.azure.net/keys/kek"));

        Assert.Equal(1, resultado.Codigo);
        Assert.Empty(resultado.Salida.Trim());
        Assert.Contains("https", resultado.Error, StringComparison.Ordinal);
    }
}
