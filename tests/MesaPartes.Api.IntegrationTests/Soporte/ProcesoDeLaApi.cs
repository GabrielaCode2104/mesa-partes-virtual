using System.Diagnostics;

namespace MesaPartes.Api.IntegrationTests.Soporte;

/// <summary>
/// Ejecuta <c>MesaPartes.Api.dll</c> como lo haría la persona responsable (<c>dotnet MesaPartes.Api.dll &lt;argumento&gt;</c>),
/// para probar los modos de línea de comandos de <c>Program.cs</c> (T047, T142): se atienden antes de registrar los servicios, así
/// que no exigen base de datos ni el resto de la configuración.
/// </summary>
internal static class ProcesoDeLaApi
{
    public static async Task<(int Codigo, string Salida, string Error)> EjecutarAsync(
        string argumento, string entorno, params (string Nombre, string Valor)[] variables)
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
        info.ArgumentList.Add(argumento);
        info.Environment["ASPNETCORE_ENVIRONMENT"] = entorno;
        info.Environment["DOTNET_ENVIRONMENT"] = entorno;

        // Lo que la máquina de quien ejecuta la prueba tenga configurado no debe cambiar su resultado.
        foreach (var nombre in info.Environment.Keys.Where(n => n.StartsWith("Cifrado__", StringComparison.OrdinalIgnoreCase)
                     || n.StartsWith("BaseDeDatos__", StringComparison.OrdinalIgnoreCase)
                     || n.StartsWith("ConnectionStrings__", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            info.Environment.Remove(nombre);
        }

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
    /// pruebas. La solución compilada lo deja en <c>src/MesaPartes.Api/bin/&lt;configuración&gt;/net10.0</c> o, con
    /// <c>--artifacts-path artifacts</c>, en <c>artifacts/bin/MesaPartes.Api/&lt;configuración&gt;</c>.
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

        var raiz = carpeta?.FullName ?? throw new InvalidOperationException("No se encontró MesaPartes.slnx desde " + AppContext.BaseDirectory);

        // Dos disposiciones de salida: la clásica (src/MesaPartes.Api/bin/<Configuración>/<marco>), que usa el CI con `dotnet build`, y la
        // de `--artifacts-path artifacts` (artifacts/bin/MesaPartes.Api/<configuración en minúsculas>), donde las pruebas no tienen
        // carpeta de marco: ahí el nombre de la carpeta de las pruebas es la configuración.
        string[] candidatas =
        [
            Path.Combine(raiz, "src", "MesaPartes.Api", "bin", configuracion, marco, "MesaPartes.Api.dll"),
            Path.Combine(raiz, "artifacts", "bin", "MesaPartes.Api", marco.ToLowerInvariant(), "MesaPartes.Api.dll"),
            Path.Combine(raiz, "artifacts", "bin", "MesaPartes.Api", configuracion.ToLowerInvariant(), "MesaPartes.Api.dll"),
        ];
        return candidatas.FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException("Compile la solución antes de ejecutar esta prueba. Se buscó en: " + string.Join("; ", candidatas), candidatas[0]);
    }
}
