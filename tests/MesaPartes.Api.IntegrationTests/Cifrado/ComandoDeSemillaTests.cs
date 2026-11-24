using System.Diagnostics;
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
        var resultado = await EjecutarAsync(entorno: "Production");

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
        var resultado = await EjecutarAsync(
            entorno: "Production", ("Cifrado__KeyVault__UriDeLaClave", "http://kv-ejemplo.vault.azure.net/keys/kek"));

        Assert.Equal(1, resultado.Codigo);
        Assert.Empty(resultado.Salida.Trim());
        Assert.Contains("https", resultado.Error, StringComparison.Ordinal);
    }

    private static async Task<(int Codigo, string Salida, string Error)> EjecutarAsync(
        string entorno, params (string Nombre, string Valor)[] variables)
    {
        var cancelacion = TestContext.Current.CancellationToken;
        var info = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        info.ArgumentList.Add(RutaDelEnsambladoDeLaApi());
        info.ArgumentList.Add(GeneradorDeSemillaDePlataforma.Argumento);
        info.Environment["ASPNETCORE_ENVIRONMENT"] = entorno;
        info.Environment["DOTNET_ENVIRONMENT"] = entorno;
        info.Environment.Remove("Cifrado__KeyVault__UriDeLaClave");
        foreach (var (nombre, valor) in variables)
        {
            info.Environment[nombre] = valor;
        }

        using var proceso = Process.Start(info)!;
        var salida = proceso.StandardOutput.ReadToEndAsync(cancelacion);
        var error = proceso.StandardError.ReadToEndAsync(cancelacion);
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancelacion);
        limite.CancelAfter(TimeSpan.FromSeconds(90));
        await proceso.WaitForExitAsync(limite.Token);
        return (proceso.ExitCode, await salida, await error);
    }

    /// <summary>
    /// <c>MesaPartes.Api.dll</c> con su <c>runtimeconfig.json</c>, en la misma configuración (Debug o Release) que las
    /// pruebas. La solución compilada lo deja en <c>src/MesaPartes.Api/bin/&lt;configuración&gt;/net10.0</c>.
    /// </summary>
    private static string RutaDelEnsambladoDeLaApi()
    {
        var destino = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        var marco = destino.Name;
        var configuracion = destino.Parent!.Name;

        var carpeta = destino;
        while (carpeta is not null && !File.Exists(Path.Combine(carpeta.FullName, "MesaPartes.slnx")))
        {
            carpeta = carpeta.Parent;
        }

        var ruta = Path.Combine(
            carpeta?.FullName ?? throw new InvalidOperationException("No se encontró MesaPartes.slnx desde " + AppContext.BaseDirectory),
            "src", "MesaPartes.Api", "bin", configuracion, marco, "MesaPartes.Api.dll");
        return File.Exists(ruta) ? ruta : throw new FileNotFoundException("Compile la solución antes de ejecutar esta prueba.", ruta);
    }
}
