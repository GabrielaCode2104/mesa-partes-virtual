using System.Text.Json;
using System.Xml.Linq;

namespace MesaPartes.Architecture.Tests;

/// <summary>
/// T142 (corrección): `aspire run` lanza el AppHost sin variable de entorno; si no hay un perfil de lanzamiento que fije
/// Development, .NET no carga los User Secrets y los parámetros (contraseñas de los roles y de PostgreSQL) no se resuelven.
/// </summary>
public class ConfiguracionDelAppHostTests
{
    private static string CarpetaDelAppHost() => Path.Combine(CapasDeLaSolucion.RaizDelRepositorio(), "src", "MesaPartes.AppHost");

    [Fact]
    public void El_AppHost_tiene_UserSecretsId()
    {
        var proyecto = XDocument.Load(Path.Combine(CarpetaDelAppHost(), "MesaPartes.AppHost.csproj"));

        var identificador = proyecto.Descendants("UserSecretsId").Select(e => e.Value.Trim()).FirstOrDefault();

        Assert.True(Guid.TryParse(identificador, out _), "El AppHost necesita un UserSecretsId (GUID) para sus parámetros secretos.");
    }

    [Fact]
    public void Todo_perfil_de_lanzamiento_del_AppHost_fija_el_entorno_Development()
    {
        var ruta = Path.Combine(CarpetaDelAppHost(), "Properties", "launchSettings.json");
        Assert.True(File.Exists(ruta), "Sin Properties/launchSettings.json el AppHost arranca en Production y no carga los User Secrets.");

        using var documento = JsonDocument.Parse(File.ReadAllText(ruta));
        var perfiles = documento.RootElement.GetProperty("profiles").EnumerateObject().ToList();

        Assert.NotEmpty(perfiles);
        foreach (var perfil in perfiles)
        {
            var variables = perfil.Value.GetProperty("environmentVariables");
            Assert.Equal("Development", variables.GetProperty("DOTNET_ENVIRONMENT").GetString());
            Assert.Equal("Development", variables.GetProperty("ASPNETCORE_ENVIRONMENT").GetString());
        }
    }

    /// <summary>
    /// T144 (corrección): Aspire levanta su proxy en los puertos de `applicationUrl` de la API y la comprobación de salud va a ellos.
    /// Windows reserva rangos del intervalo dinámico (49152 en adelante) y los cambia al reiniciar; si un puerto cae en uno,
    /// el proxy no puede abrirlo y la API queda "Running (Unhealthy)" con "connection refused". Por debajo de 49152 no hay reservas.
    /// </summary>
    [Fact]
    public void Los_puertos_del_perfil_de_lanzamiento_de_la_API_estan_fuera_del_intervalo_dinamico_de_Windows()
    {
        var ruta = Path.Combine(CapasDeLaSolucion.RaizDelRepositorio(), "src", "MesaPartes.Api", "Properties", "launchSettings.json");
        using var documento = JsonDocument.Parse(File.ReadAllText(ruta));

        var puertos = documento.RootElement.GetProperty("profiles").EnumerateObject()
            .Select(perfil => perfil.Value.TryGetProperty("applicationUrl", out var url) ? url.GetString() : null)
            .Where(url => url is not null)
            .SelectMany(url => url!.Split(';', StringSplitOptions.RemoveEmptyEntries))
            .Select(url => new Uri(url).Port)
            .ToList();

        Assert.NotEmpty(puertos);
        Assert.All(puertos, puerto => Assert.InRange(puerto, 1024, 49151));
    }
}
