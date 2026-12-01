using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Almacenamiento.Falso;
using MesaPartes.Infrastructure.TareasEnSegundoPlano;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Infrastructure.Almacenamiento;

/// <summary>
/// Registro del almacén de logotipos (T081, R-09). Con <c>Logotipos:R2:Endpoint</c> configurado usa Cloudflare R2; sin él, en
/// desarrollo usa el adaptador falso en memoria (no hay cuenta de Cloudflare), y fuera de desarrollo la API no arranca: nunca se
/// cae en silencio al adaptador falso en producción.
/// </summary>
/// <remarks>
/// Configuración (User Secrets o Key Vault; nunca en el repositorio): <c>Logotipos:R2:Endpoint</c> (por ejemplo
/// <c>https://{cuenta}.r2.cloudflarestorage.com</c>), <c>Logotipos:R2:Bucket</c> (por defecto <c>mpv-logotipos</c>),
/// <c>Logotipos:R2:ClaveDeAcceso</c> y <c>Logotipos:R2:ClaveSecreta</c>.
/// </remarks>
public static class AlmacenamientoConfiguracion
{
    public const string BucketPorDefecto = "mpv-logotipos";

    public static IServiceCollection AgregarAlmacenDeLogotipos(
        this IServiceCollection servicios, IConfiguration configuracion, string dominioBase, bool esDesarrollo, bool hayServidorDeTrabajos)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);
        ArgumentException.ThrowIfNullOrWhiteSpace(dominioBase);

        if (hayServidorDeTrabajos)
        {
            servicios.AddSingleton<IProgramadorDeLimpiezaDeLogotipos, ProgramadorDeLimpiezaDeLogotipos>();
        }
        else
        {
            servicios.AddSingleton<IProgramadorDeLimpiezaDeLogotipos, ProgramadorDeLimpiezaInactivo>();
        }

        servicios.AddScoped<LimpiezaDeLogotiposJob>();

        var endpoint = configuracion["Logotipos:R2:Endpoint"];
        if (!string.IsNullOrWhiteSpace(endpoint))
        {
            var bucket = configuracion["Logotipos:R2:Bucket"];
            var claveDeAcceso = Requerida(configuracion["Logotipos:R2:ClaveDeAcceso"], "Logotipos:R2:ClaveDeAcceso");
            var claveSecreta = Requerida(configuracion["Logotipos:R2:ClaveSecreta"], "Logotipos:R2:ClaveSecreta");
            servicios.AddSingleton<IAlmacenDeLogotipos>(proveedor => new AlmacenDeLogotipos(
                AlmacenDeLogotipos.CrearClienteS3(endpoint, claveDeAcceso, claveSecreta),
                string.IsNullOrWhiteSpace(bucket) ? BucketPorDefecto : bucket,
                dominioBase,
                proveedor.GetRequiredService<IProgramadorDeLimpiezaDeLogotipos>()));
        }
        else if (esDesarrollo)
        {
            // `Plataforma:Puerto` es el ajuste del proxy de desarrollo (T144, User Secrets): con el Worker delante, el logotipo se
            // sirve por /api/dev/logotipos en el mismo origen (P060); sin él (las pruebas) conserva la URL del dominio estático.
            var urlsDeDesarrollo = !string.IsNullOrWhiteSpace(configuracion["Plataforma:Puerto"]);
            // T155: en el desarrollo real (con el proxy) los logotipos se guardan también en una carpeta local ignorada por git
            // (`Logotipos:CarpetaLocal`, por defecto `.dev-datos/logotipos` en el directorio de trabajo) para sobrevivir a los
            // reinicios del AppHost. Las pruebas no usan el proxy y siguen en memoria.
            var carpetaLocal = urlsDeDesarrollo
                ? configuracion["Logotipos:CarpetaLocal"] is { Length: > 0 } configurada
                    ? configurada
                    : Path.Combine(Directory.GetCurrentDirectory(), ".dev-datos", "logotipos")
                : null;
            servicios.AddSingleton(new AlmacenDeLogotiposFalso(dominioBase, urlsDeDesarrollo, carpetaLocal));
            servicios.AddSingleton<IAlmacenDeLogotipos>(proveedor => proveedor.GetRequiredService<AlmacenDeLogotiposFalso>());
            servicios.AddSingleton<ILectorDeLogotiposDeDesarrollo>(proveedor => proveedor.GetRequiredService<AlmacenDeLogotiposFalso>());
        }
        else
        {
            throw new InvalidOperationException(
                "Falta la configuración Logotipos:R2:Endpoint; fuera de desarrollo la API no arranca sin el almacén de logotipos de Cloudflare R2.");
        }

        return servicios;
    }

    private static string Requerida(string? valor, string nombre)
        => string.IsNullOrWhiteSpace(valor)
            ? throw new InvalidOperationException($"Falta la configuración {nombre}; la API no puede arrancar sin ella.")
            : valor;
}
