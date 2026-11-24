using System.Runtime.CompilerServices;
using System.Text.Json;

namespace MesaPartes.Api.IntegrationTests.Nube;

/// <summary>
/// Cadenas de conexión de Neon para las pruebas de la categoría <c>Cloud</c> (T040). Se leen de variables de entorno
/// (<c>ConnectionStrings__Aplicacion</c>, <c>Neon__Pooler__Aplicacion</c>…) o, si no existen, de los User Secrets de
/// <c>MesaPartes.Api</c> (T039). En el CI no existen y las pruebas se omiten solas. Nunca se escribe un valor en pantalla.
/// </summary>
public static class ConfiguracionDeNube
{
    /// <summary>Identificador de User Secrets de <c>MesaPartes.Api</c> (T044); no es un secreto.</summary>
    private const string IdDeSecretos = "54419334-f2ec-4f4d-9931-7ea31971a63b";

    private static readonly string[] Claves =
    [
        "ConnectionStrings:Aplicacion",
        "ConnectionStrings:Cifrado",
        "ConnectionStrings:Hangfire",
        "ConnectionStrings:Migrador",
        "Neon:Pooler:Aplicacion",
    ];

    private static readonly Lazy<IReadOnlyDictionary<string, string>> Valores = new(Cargar);

    /// <summary>Verdadero si existen las cinco cadenas que usan las pruebas de Nube.</summary>
    public static bool HayCadenas => Claves.All(clave => Valores.Value.ContainsKey(clave));

    public static string Aplicacion => Valores.Value["ConnectionStrings:Aplicacion"];

    public static string Cifrado => Valores.Value["ConnectionStrings:Cifrado"];

    public static string Hangfire => Valores.Value["ConnectionStrings:Hangfire"];

    public static string Migrador => Valores.Value["ConnectionStrings:Migrador"];

    public static string PoolerAplicacion => Valores.Value["Neon:Pooler:Aplicacion"];

    private static Dictionary<string, string> Cargar()
    {
        var valores = new Dictionary<string, string>(StringComparer.Ordinal);
        var archivo = RutaDeSecretos();
        if (archivo is not null && File.Exists(archivo))
        {
            try
            {
                using var documento = JsonDocument.Parse(File.ReadAllText(archivo));
                foreach (var propiedad in documento.RootElement.EnumerateObject())
                {
                    if (propiedad.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(propiedad.Value.GetString()))
                    {
                        valores[propiedad.Name] = propiedad.Value.GetString()!;
                    }
                }
            }
            catch (Exception excepcion) when (excepcion is JsonException or IOException or UnauthorizedAccessException)
            {
                // Un archivo ilegible equivale a no tener cadenas: las pruebas se omiten.
            }
        }

        // Las variables de entorno tienen prioridad, como en la configuración de ASP.NET Core.
        foreach (var clave in Claves)
        {
            var entorno = Environment.GetEnvironmentVariable(clave.Replace(":", "__", StringComparison.Ordinal));
            if (!string.IsNullOrWhiteSpace(entorno))
            {
                valores[clave] = entorno;
            }
        }

        return valores;
    }

    private static string? RutaDeSecretos()
    {
        var inicio = OperatingSystem.IsWindows()
            ? Environment.GetEnvironmentVariable("APPDATA")
            : Environment.GetEnvironmentVariable("HOME") is { Length: > 0 } casa ? Path.Combine(casa, ".microsoft") : null;
        if (string.IsNullOrEmpty(inicio))
        {
            return null;
        }

        return OperatingSystem.IsWindows()
            ? Path.Combine(inicio, "Microsoft", "UserSecrets", IdDeSecretos, "secrets.json")
            : Path.Combine(inicio, "usersecrets", IdDeSecretos, "secrets.json");
    }
}

/// <summary>
/// Prueba contra Neon: se omite sola si no existen las cadenas de <see cref="ConfiguracionDeNube"/> (como en el CI). Se
/// ejecuta a mano con <c>--filter-trait "Categoria=Cloud"</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class FactDeNubeAttribute : FactAttribute
{
    public FactDeNubeAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        Skip = "No hay cadenas de conexión de Neon (ConnectionStrings:Aplicacion, Cifrado, Hangfire, Migrador y Neon:Pooler:Aplicacion).";
        SkipUnless = nameof(ConfiguracionDeNube.HayCadenas);
        SkipType = typeof(ConfiguracionDeNube);
    }
}
