using Microsoft.AspNetCore.Hosting;

namespace MesaPartes.Api.IntegrationTests.Soporte;

/// <summary>
/// Aísla la API que arrancan las pruebas de la configuración del equipo de quien las ejecuta. En Development la API lee los
/// User Secrets de <c>MesaPartes.Api</c> (T044), donde también están las cadenas de la nube (Neon en T039, Upstash en T057) y
/// los ajustes de desarrollo local (<c>Plataforma:Esquema</c> y <c>Plataforma:Puerto</c>). Sin este aislamiento, cada prueba de
/// integración usaría el Redis de Upstash como nivel distribuido de la caché y arrancaría un servidor de Hangfire contra Neon:
/// gasta el cupo mensual de comandos y mezcla en la caché compartida lo que dejó una prueba anterior (por ejemplo, la
/// resolución del subdominio <c>errores</c> con el identificador de otra institución, que hacía fallar la creación de claves con
/// una violación de clave foránea y respondía 500); y los enlaces de las invitaciones salían con <c>http</c> y el puerto local.
/// </summary>
internal static class AislamientoDeConfiguracion
{
    /// <summary>
    /// Configuración que una prueba nunca debe heredar de la máquina, con el valor neutro que la sustituye: vacío para los
    /// recursos de la nube y la elección del proveedor de claves (T047), y los valores por defecto de producción para el
    /// esquema y el puerto de los enlaces (el código solo aplica <c>https</c> si la clave es nula, no si está vacía). Las
    /// pruebas que necesitan otro valor lo fijan después con su propio <c>UseSetting</c>.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> ValoresNeutros = new Dictionary<string, string>
    {
        ["ConnectionStrings:Redis"] = string.Empty,
        ["ConnectionStrings:Hangfire"] = string.Empty,
        ["Cifrado:Proveedor"] = string.Empty,
        ["Cifrado:KeyVault:UriDeLaClave"] = string.Empty,
        ["Cifrado:SemillaDePlataformaEnvuelta"] = string.Empty,
        ["Plataforma:Esquema"] = "https",
        ["Plataforma:Puerto"] = string.Empty,
    };

    public static IEnumerable<string> ClavesAjenasALaPrueba => ValoresNeutros.Keys;

    /// <summary>
    /// Fija <see cref="ValoresNeutros"/> en el constructor del host. Debe llamarse antes de los <c>UseSetting</c> propios de la
    /// prueba, que prevalecen si repiten una clave.
    /// </summary>
    public static IWebHostBuilder Aislar(this IWebHostBuilder constructor)
    {
        ArgumentNullException.ThrowIfNull(constructor);
        foreach (var (clave, valor) in ValoresNeutros)
        {
            constructor.UseSetting(clave, valor);
        }

        return constructor;
    }
}
