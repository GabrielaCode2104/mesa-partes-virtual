using System.Runtime.CompilerServices;
using System.Text.Json;

namespace MesaPartes.Api.IntegrationTests.Nube;

/// <summary>
/// Cadenas de la nube para las pruebas de la categoría <c>Cloud</c> (T040 y T058): las de Neon (<c>Neon:Directo:*</c> y
/// <c>Neon:Pooler:*</c>) y la de Upstash (<c>Upstash:Redis</c>). Se leen de variables de entorno (<c>Neon__Directo__Aplicacion</c>,
/// <c>Upstash__Redis</c>…) o, si no existen, del almacén de User Secrets propio de este proyecto (P041), el mismo que usan los
/// scripts de <c>tools/</c>; la API no lo lee, así que nunca ve estas claves. En el CI no existen y las pruebas se omiten solas.
/// Nunca se escribe un valor en pantalla.
/// </summary>
public static class ConfiguracionDeNube
{
    /// <summary>Identificador de User Secrets de este proyecto de pruebas (<c>UserSecretsId</c> de su <c>.csproj</c>); no es un secreto.</summary>
    private const string IdDeSecretos = "0445b9ff-8131-44c0-92eb-a72ef92db79a";

    private static readonly string[] ClavesDeNeon =
    [
        "Neon:Directo:Aplicacion",
        "Neon:Directo:Cifrado",
        "Neon:Directo:Hangfire",
        "Neon:Directo:Migrador",
        "Neon:Pooler:Aplicacion",
    ];

    private const string ClaveDeRedis = "Upstash:Redis";

    private static readonly string[] ClavesDeR2 =
    [
        "R2:Endpoint",
        "R2:Bucket",
        "R2:ClaveDeAcceso",
        "R2:ClaveSecreta",
    ];

    private static readonly string[] Claves = [.. ClavesDeNeon, ClaveDeRedis, .. ClavesDeR2];

    private static readonly Lazy<IReadOnlyDictionary<string, string>> Valores = new(Cargar);

    /// <summary>Verdadero si existen las cinco cadenas de Neon que usan las pruebas de Nube (T040).</summary>
    public static bool HayCadenas => ClavesDeNeon.All(clave => Valores.Value.ContainsKey(clave));

    /// <summary>Verdadero si existe la cadena de Redis de Upstash (T057) que usan las pruebas de T058.</summary>
    public static bool HayRedis => Valores.Value.ContainsKey(ClaveDeRedis);

    /// <summary>Verdadero si existen las cuatro claves de Cloudflare R2 que usan las pruebas de T081.</summary>
    public static bool HayR2 => ClavesDeR2.All(clave => Valores.Value.ContainsKey(clave));

    public static string R2Endpoint => Valores.Value["R2:Endpoint"];

    public static string R2Bucket => Valores.Value["R2:Bucket"];

    public static string R2ClaveDeAcceso => Valores.Value["R2:ClaveDeAcceso"];

    public static string R2ClaveSecreta => Valores.Value["R2:ClaveSecreta"];

    public static string Redis => Valores.Value[ClaveDeRedis];

    public static string Aplicacion => Valores.Value["Neon:Directo:Aplicacion"];

    public static string Cifrado => Valores.Value["Neon:Directo:Cifrado"];

    public static string Hangfire => Valores.Value["Neon:Directo:Hangfire"];

    public static string Migrador => Valores.Value["Neon:Directo:Migrador"];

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
        Skip = "No hay cadenas de conexión de Neon (Neon:Directo:Aplicacion, Cifrado, Hangfire, Migrador y Neon:Pooler:Aplicacion).";
        SkipUnless = nameof(ConfiguracionDeNube.HayCadenas);
        SkipType = typeof(ConfiguracionDeNube);
    }
}

/// <summary>
/// Prueba contra Upstash (T058): se omite sola si no existe <c>Upstash:Redis</c> (como en el CI). Se ejecuta a mano
/// con <c>--filter-trait "Categoria=Cloud"</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class FactDeUpstashAttribute : FactAttribute
{
    public FactDeUpstashAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        Skip = "No hay cadena de conexión de Redis de Upstash (Upstash:Redis).";
        SkipUnless = nameof(ConfiguracionDeNube.HayRedis);
        SkipType = typeof(ConfiguracionDeNube);
    }
}

/// <summary>
/// Prueba contra Cloudflare R2 (T081): se omite sola si no existen las cuatro claves <c>R2:*</c> (como en el CI y mientras no haya
/// cuenta, T088). Se ejecuta a mano con <c>--filter-trait "Categoria=Cloud"</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class FactDeR2Attribute : FactAttribute
{
    public FactDeR2Attribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        Skip = "No hay credenciales de Cloudflare R2 (R2:Endpoint, R2:Bucket, R2:ClaveDeAcceso y R2:ClaveSecreta).";
        SkipUnless = nameof(ConfiguracionDeNube.HayR2);
        SkipType = typeof(ConfiguracionDeNube);
    }
}
