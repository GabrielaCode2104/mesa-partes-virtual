namespace MesaPartes.Application.Puertos;

/// <summary>
/// Caché de dos niveles (memoria y Redis) con claves calificadas por institución (R-10, principio VI). Nunca se cachean
/// datos personales. La caída de Redis degrada al nivel de memoria y a la base de datos sin interrumpir el servicio.
/// </summary>
public interface ICacheDeInstitucion
{
    /// <summary>
    /// Devuelve el valor guardado o lo crea con <paramref name="fabrica"/>. La clave real siempre lleva el ámbito:
    /// <c>inst:{institucion}:</c> para datos de una institución o <c>plat:</c> para datos de plataforma
    /// (<paramref name="institucionId"/> nulo), de modo que ninguna clave de una institución coincide con la de otra.
    /// Cada entrada lleva además la etiqueta de su institución (<see cref="ClavesDeCache.EtiquetaDeInstitucion"/>).
    /// </summary>
    /// <param name="soloEnMemoria">
    /// Solo nivel de memoria: nunca se envía a Redis (por ejemplo, las claves de datos descifradas). Estas entradas no
    /// llevan etiquetas (HybridCache consulta las invalidaciones de etiquetas en Redis); se invalidan por clave.
    /// </param>
    ValueTask<T> ObtenerOCrearAsync<T>(
        Guid? institucionId,
        string clave,
        Func<CancellationToken, ValueTask<T>> fabrica,
        TimeSpan vigencia,
        IEnumerable<string>? etiquetas = null,
        bool soloEnMemoria = false,
        CancellationToken cancelacion = default);

    /// <summary>Invalida una entrada concreta.</summary>
    ValueTask InvalidarAsync(Guid? institucionId, string clave, CancellationToken cancelacion = default);

    /// <summary>Invalida todas las entradas con la etiqueta (por ejemplo, las sesiones de un usuario o una institución).</summary>
    ValueTask InvalidarEtiquetaAsync(string etiqueta, CancellationToken cancelacion = default);
}

/// <summary>Claves, vigencias y etiquetas de lo que se cachea (R-10).</summary>
public static class ClavesDeCache
{
    public static readonly TimeSpan VigenciaDeSubdominio = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan VigenciaDeIdentidad = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan VigenciaDeSesion = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan VigenciaDeClaveDeDatos = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan VigenciaDeCalendario = TimeSpan.FromMinutes(10);

    /// <summary>Resolución de subdominio (se invalida al registrar, desactivar o reactivar una institución).</summary>
    public static string Subdominio(string subdominio) => $"sub:{subdominio.ToLowerInvariant()}";

    /// <summary>Identidad visual pública de una institución.</summary>
    public static string Identidad(Guid institucionId) => $"ident:{institucionId:D}";

    /// <summary>Validación de una sesión; se invalida por la etiqueta del usuario.</summary>
    public static string Sesion(Guid sesionId) => $"ses:{sesionId:D}";

    /// <summary>Horario y días inhábiles de una institución.</summary>
    public static string Calendario(Guid institucionId) => $"cal:{institucionId:D}";

    /// <summary>Etiqueta que agrupa todo lo cacheado de una institución.</summary>
    public static string EtiquetaDeInstitucion(Guid institucionId) => $"inst:{institucionId:D}";

    /// <summary>Etiqueta que agrupa las sesiones de un usuario (revocación por usuario).</summary>
    public static string EtiquetaDeUsuario(Guid usuarioId) => $"usuario:{usuarioId:D}";
}
