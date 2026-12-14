using System.Security.Cryptography;
using System.Text.RegularExpressions;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;

namespace MesaPartes.Application.Puertos;

/// <summary>Logotipo ya guardado: su clave de objeto, el tipo de contenido fijado por el servidor y sus dimensiones.</summary>
public sealed record LogotipoGuardado(string Clave, string TipoDeContenido, int Ancho, int Alto);

/// <summary>
/// Almacén de logotipos de las instituciones (R-09, FR-001, FR-003, FR-006). El adaptador de producción habla con Cloudflare R2 por
/// la API compatible con S3; el falso guarda en memoria para las pruebas y el desarrollo local. Todo adaptador valida el contenido
/// con <see cref="Logotipo"/> (PNG, JPEG o WebP por firma de bytes, hasta 1 MB, sin SVG) antes de guardar nada.
/// </summary>
public interface IAlmacenDeLogotipos
{
    /// <summary>
    /// Valida y guarda el logotipo con la clave <see cref="ClavesDeLogotipo"/> (hash del contenido) y el <c>Content-Type</c> que
    /// corresponde al formato detectado, nunca el declarado por quien lo sube. Guardar dos veces el mismo contenido es idempotente.
    /// Errores: <c>logotipo_formato_invalido</c>, <c>logotipo_dimensiones_invalidas</c>, <c>logotipo_proporcion_invalida</c> y <c>logotipo_demasiado_grande</c>; en todos no se guarda nada.
    /// </summary>
    Task<Resultado<LogotipoGuardado>> GuardarAsync(Guid institucionId, ReadOnlyMemory<byte> contenido, CancellationToken cancelacion);

    /// <summary>Elimina el objeto. Eliminar uno inexistente no falla. Solo acepta claves de logotipo (<see cref="ClavesDeLogotipo.EsValida"/>).</summary>
    Task EliminarAsync(string clave, CancellationToken cancelacion);

    /// <summary>
    /// Programa la eliminación del logotipo anterior para después de <paramref name="espera"/> (limpieza diferida, R-09): mientras
    /// tanto las páginas y cachés que aún lo muestran siguen funcionando. Si el logotipo volvió a ser el vigente, el trabajo no lo borra.
    /// </summary>
    void ProgramarEliminacion(string clave, TimeSpan espera);

    /// <summary>URL pública del logotipo en el dominio estático de la plataforma.</summary>
    string UrlPublica(string clave);
}

/// <summary>
/// Clave de objeto de un logotipo: <c>instituciones/{institucion_id}/logotipo/{sha256}.{ext}</c> (R-09). El nombre contiene el hash
/// del contenido, así que cada logotipo nuevo tiene una URL nueva y no hay que invalidar cachés; el prefijo por institución impide
/// que una institución pise el objeto de otra.
/// </summary>
public static partial class ClavesDeLogotipo
{
    /// <summary>Espera antes de borrar el logotipo anterior: 24 horas (R-09).</summary>
    public static readonly TimeSpan EsperaDeLaLimpieza = TimeSpan.FromHours(24);

    /// <summary>Control de caché de los objetos: el nombre cambia con el contenido, así que son inmutables.</summary>
    public const string ControlDeCache = "public, max-age=31536000, immutable";

    /// <summary>Clave a partir del contenido ya validado.</summary>
    public static string DeContenido(Guid institucionId, ReadOnlySpan<byte> contenido, InformacionDeLogotipo informacion)
    {
        ArgumentNullException.ThrowIfNull(informacion);
        return Construir(institucionId, Convert.ToHexStringLower(SHA256.HashData(contenido)), informacion.Extension);
    }

    /// <summary>Clave con un hash SHA-256 en hexadecimal minúsculo (64 caracteres) y una extensión permitida.</summary>
    public static string Construir(Guid institucionId, string hashHexadecimal, string extension)
    {
        ArgumentNullException.ThrowIfNull(hashHexadecimal);
        ArgumentNullException.ThrowIfNull(extension);
        if (!HashValido().IsMatch(hashHexadecimal) || extension is not ("png" or "jpg" or "webp"))
        {
            throw new ArgumentException("El hash debe ser un SHA-256 en hexadecimal y la extensión png, jpg o webp.");
        }

        return $"instituciones/{institucionId:D}/logotipo/{hashHexadecimal}.{extension}";
    }

    /// <summary>Indica si la cadena es exactamente una clave de logotipo (nunca una ruta arbitraria del bucket).</summary>
    public static bool EsValida(string? clave) => clave is not null && FormatoDeClave().IsMatch(clave);

    /// <summary>URL pública: <c>https://static.{dominio base}/{clave}</c> (CSP: <c>img-src</c> permite ese origen).</summary>
    public static string UrlPublica(string dominioBase, string clave)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dominioBase);
        if (!EsValida(clave))
        {
            throw new ArgumentException("La clave no es la de un logotipo.", nameof(clave));
        }

        return $"https://static.{dominioBase.Trim().ToLowerInvariant()}/{clave}";
    }

    /// <summary>
    /// URL de desarrollo con el almacén falso: <c>/api/dev/logotipos/{clave}</c>, relativa al origen de la interfaz y servida por
    /// la API a través del Worker (P060). El dominio estático no existe en local y la política de contenido no lo admite.
    /// </summary>
    public static string UrlDeDesarrollo(string clave)
    {
        if (!EsValida(clave))
        {
            throw new ArgumentException("La clave no es la de un logotipo.", nameof(clave));
        }

        return $"/api/dev/logotipos/{clave}";
    }

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex HashValido();

    [GeneratedRegex("^instituciones/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/logotipo/[0-9a-f]{64}\\.(png|jpg|webp)$")]
    private static partial Regex FormatoDeClave();
}
