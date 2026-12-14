using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Almacenamiento.Falso;
using MesaPartes.Infrastructure.TareasEnSegundoPlano;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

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

    public const string BucketDeDocumentosPorDefecto = "mpv-documentos";

    /// <summary>
    /// Registro del almacén de documentos adjuntos (T250, R-205). <c>Documentos:Almacen</c> elige <c>Memoria</c>, <c>Local</c> o
    /// <c>R2</c>. Sin valor: en desarrollo, <c>Local</c> si hay proxy de desarrollo (<c>Plataforma:Puerto</c>, el AppHost) y
    /// <c>Memoria</c> si no (las pruebas); fuera de desarrollo, <c>R2</c>, y sin su configuración la API no arranca. <c>Memoria</c> y
    /// <c>Local</c> no se aceptan fuera de desarrollo. Configuración de R2 (User Secrets o Key Vault): <c>Documentos:R2:Endpoint</c>,
    /// <c>Documentos:R2:Bucket</c> (por defecto <c>mpv-documentos</c>), <c>Documentos:R2:ClaveDeAcceso</c> y
    /// <c>Documentos:R2:ClaveSecreta</c>.
    /// </summary>
    public static IServiceCollection AgregarAlmacenDeDocumentos(this IServiceCollection servicios, IConfiguration configuracion, bool esDesarrollo)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        var tipo = configuracion["Documentos:Almacen"] is { Length: > 0 } elegido
            ? elegido
            : !esDesarrollo ? "R2" : string.IsNullOrWhiteSpace(configuracion["Plataforma:Puerto"]) ? "Memoria" : "Local";
        if (!esDesarrollo && tipo != "R2")
        {
            throw new InvalidOperationException("Fuera de desarrollo los documentos solo se guardan en Cloudflare R2 (Documentos:Almacen = R2).");
        }

        switch (tipo)
        {
            case "Memoria":
                servicios.AddSingleton<AlmacenDeDocumentosEnMemoria>();
                servicios.AddSingleton<IAlmacenDeObjetos>(proveedor => proveedor.GetRequiredService<AlmacenDeDocumentosEnMemoria>());
                break;
            case "Local":
                var carpeta = configuracion["Documentos:CarpetaLocal"] is { Length: > 0 } configurada
                    ? configurada
                    : Path.Combine(Directory.GetCurrentDirectory(), ".dev-datos", "documentos");
                servicios.AddSingleton<IAlmacenDeObjetos>(new AlmacenDeDocumentosLocal(carpeta));
                break;
            case "R2":
                var endpoint = Requerida(configuracion["Documentos:R2:Endpoint"], "Documentos:R2:Endpoint");
                var claveDeAcceso = Requerida(configuracion["Documentos:R2:ClaveDeAcceso"], "Documentos:R2:ClaveDeAcceso");
                var claveSecreta = Requerida(configuracion["Documentos:R2:ClaveSecreta"], "Documentos:R2:ClaveSecreta");
                var bucket = configuracion["Documentos:R2:Bucket"] is { Length: > 0 } b ? b : BucketDeDocumentosPorDefecto;
                servicios.AddSingleton<IAlmacenDeObjetos>(proveedor => new AlmacenDeDocumentosR2(
                    AlmacenDeLogotipos.CrearClienteS3(endpoint, claveDeAcceso, claveSecreta), bucket,
                    proveedor.GetService<ILogger<AlmacenDeDocumentosR2>>()));
                break;
            default:
                throw new InvalidOperationException($"Documentos:Almacen = «{tipo}» no es válido; use Memoria, Local o R2.");
        }

        servicios.AddScoped<IAlmacenDeDocumentos, AlmacenDeDocumentosCifrado>();
        return servicios;
    }

    private static string Requerida(string? valor, string nombre)
        => string.IsNullOrWhiteSpace(valor)
            ? throw new InvalidOperationException($"Falta la configuración {nombre}; la API no puede arrancar sin ella.")
            : valor;
}
