using MesaPartes.Application.Puertos;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace MesaPartes.Infrastructure.Cache;

/// <summary>
/// Registro de HybridCache con Redis como nivel distribuido (T056, R-10). Sin cadena de Redis queda solo el nivel de
/// memoria. La conexión a Redis nunca bloquea el arranque ni una solicitud: <c>AbortOnConnectFail</c> es falso y los
/// tiempos de espera son cortos, de modo que si Redis cae el servicio sigue con la memoria y la base de datos.
/// </summary>
public static class CacheConfiguracion
{
    /// <summary>Tiempo máximo de conexión y de cada operación contra Redis.</summary>
    public static readonly TimeSpan TiempoDeEsperaDeRedis = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Prefijo de todas las claves en Redis para un entorno (R-10, P040): <c>mpv:{entorno}:</c>. Separa entornos que comparten
    /// un mismo Redis (la resolución de subdominio guarda identificadores de institución que solo existen en la base de datos
    /// de su entorno). El nombre del entorno se pasa a minúsculas y todo carácter distinto de letras, dígitos, guion y guion
    /// bajo se cambia por un guion; si no queda nada, lanza <see cref="ArgumentException"/>.
    /// </summary>
    public static string PrefijoDeInstancia(string entorno)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entorno);

        var nombre = new string(entorno.Trim().ToLowerInvariant()
            .Select(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_' ? c : '-')
            .ToArray());
        return nombre.Trim('-').Length == 0
            ? throw new ArgumentException("El nombre del entorno no tiene ningún carácter válido para el prefijo de la caché.", nameof(entorno))
            : $"mpv:{nombre}:";
    }

    /// <summary>Tamaño máximo de una entrada del caché.</summary>
    public const long TamanoMaximoDeEntrada = 64 * 1024;

    /// <summary>
    /// Registra <see cref="ICacheDeInstitucion"/>. <paramref name="cadenaDeRedis"/> viene de
    /// <c>ConnectionStrings:Redis</c> (la inyecta Aspire en desarrollo); nunca va en el código. <paramref name="entorno"/> es el
    /// nombre del entorno de la aplicación y forma parte del prefijo de las claves (<see cref="PrefijoDeInstancia"/>); se
    /// valida aunque no haya Redis, para que un entorno mal nombrado no se descubra solo al configurarlo.
    /// </summary>
    public static IServiceCollection AgregarCacheDeInstitucion(this IServiceCollection servicios, string? cadenaDeRedis, string entorno)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        var prefijo = PrefijoDeInstancia(entorno);

        servicios.AddHybridCache(opciones =>
        {
            opciones.MaximumPayloadBytes = TamanoMaximoDeEntrada;
            opciones.MaximumKeyLength = 256;
        });

        if (!string.IsNullOrWhiteSpace(cadenaDeRedis))
        {
            servicios.AddStackExchangeRedisCache(opciones =>
            {
                opciones.InstanceName = prefijo;
                opciones.ConfigurationOptions = ConfigurarRedis(cadenaDeRedis);
            });
        }

        servicios.AddSingleton<ICacheDeInstitucion, CacheDeInstitucion>();
        return servicios;
    }

    /// <summary>Opciones de conexión que degradan en vez de fallar cuando Redis no responde.</summary>
    public static ConfigurationOptions ConfigurarRedis(string cadenaDeRedis)
    {
        var opciones = ConfigurationOptions.Parse(cadenaDeRedis);
        opciones.AbortOnConnectFail = false;
        opciones.ConnectTimeout = (int)TiempoDeEsperaDeRedis.TotalMilliseconds;
        opciones.AsyncTimeout = (int)TiempoDeEsperaDeRedis.TotalMilliseconds;
        opciones.SyncTimeout = (int)TiempoDeEsperaDeRedis.TotalMilliseconds;
        opciones.ConnectRetry = 1;
        return opciones;
    }
}

/// <summary>Implementación de <see cref="ICacheDeInstitucion"/> sobre HybridCache.</summary>
public sealed partial class CacheDeInstitucion(HybridCache cache, ILogger<CacheDeInstitucion> registro) : ICacheDeInstitucion
{
    /// <summary>Clave real: siempre con el ámbito de institución o de plataforma.</summary>
    public static string ClaveCalificada(Guid? institucionId, string clave)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clave);
        return institucionId is { } id ? $"inst:{id:D}:{clave}" : $"plat:{clave}";
    }

    public async ValueTask<T> ObtenerOCrearAsync<T>(
        Guid? institucionId,
        string clave,
        Func<CancellationToken, ValueTask<T>> fabrica,
        TimeSpan vigencia,
        IEnumerable<string>? etiquetas = null,
        bool soloEnMemoria = false,
        CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(fabrica);

        var etiquetasDeLaEntrada = new List<string>(etiquetas ?? []);
        if (institucionId is { } id && !soloEnMemoria)
        {
            etiquetasDeLaEntrada.Add(ClavesDeCache.EtiquetaDeInstitucion(id));
        }

        var opciones = new HybridCacheEntryOptions
        {
            Expiration = vigencia,
            LocalCacheExpiration = vigencia,
            Flags = soloEnMemoria ? HybridCacheEntryFlags.DisableDistributedCache : HybridCacheEntryFlags.None,
        };

        return await cache.GetOrCreateAsync(
            ClaveCalificada(institucionId, clave), fabrica, opciones, etiquetasDeLaEntrada, cancelacion);
    }

    // Si Redis no responde, invalidar no puede fallar la operación de negocio (por ejemplo, revocar una sesión): se
    // registra el aviso y la entrada local ya se retiró; las demás réplicas la verán expirar por su vigencia (30 s a 10 min).
    public async ValueTask InvalidarAsync(Guid? institucionId, string clave, CancellationToken cancelacion = default)
    {
        try
        {
            await cache.RemoveAsync(ClaveCalificada(institucionId, clave), cancelacion);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            AvisarFalloDeInvalidacion(ex, "una entrada");
        }
    }

    public async ValueTask InvalidarEtiquetaAsync(string etiqueta, CancellationToken cancelacion = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(etiqueta);
        try
        {
            await cache.RemoveByTagAsync(etiqueta, cancelacion);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            AvisarFalloDeInvalidacion(ex, "una etiqueta");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo invalidar {Objeto} del caché distribuido; se degrada a su vigencia.")]
    private partial void AvisarFalloDeInvalidacion(Exception excepcion, string objeto);
}
