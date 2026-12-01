using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Infrastructure.Cifrado;

/// <summary>
/// Entrega las claves de cada institución desde <c>claves_institucion</c> (T042, R-05). Las claves se guardan
/// envueltas con la clave maestra y se desenvuelven aquí; las claves en claro viven solo en una caché en memoria con
/// vida de 10 minutos (nunca en Redis, en registros ni en disco). Se conservan todas las versiones para descifrar los
/// datos antiguos. Si una institución todavía no tiene claves se crea la versión 1 al primer uso. El ámbito de
/// plataforma (<see cref="Guid.Empty"/>) usa claves derivadas de la clave maestra, porque no tiene fila de
/// institución.
/// </summary>
public sealed class ProveedorDeClavesDeInstitucion(
    IRepositorioDeClaves repositorio, IEnvolturaDeClaveMaestra envoltura, IReloj reloj) : IProveedorDeClaves
{
    /// <summary>Vida máxima de una clave en la caché de memoria.</summary>
    public static readonly TimeSpan VidaDeLaCache = TimeSpan.FromMinutes(10);

    private const int VersionDePlataforma = 1;
    private const int TamanoDeClave = 32;

    private readonly ConcurrentDictionary<Guid, Entrada<int>> _versionesActivas = new();
    private readonly ConcurrentDictionary<(Guid Institucion, int Version), Entrada<byte[]>> _clavesDeDatos = new();
    private readonly ConcurrentDictionary<Guid, Entrada<byte[]>> _clavesDeIndice = new();

    public int VersionActiva(Guid institucionId)
    {
        if (institucionId == Guid.Empty)
        {
            return VersionDePlataforma;
        }

        return DeLaCache(_versionesActivas, institucionId, () => ObtenerOCrearActiva(institucionId).Version);
    }

    public byte[] ObtenerClaveDeDatos(Guid institucionId, int version)
    {
        if (institucionId == Guid.Empty)
        {
            return version == VersionDePlataforma
                ? envoltura.ClaveDePlataforma("datos")
                : throw new KeyNotFoundException($"No existe la versión {version} de la clave de datos de plataforma.");
        }

        return DeLaCache(_clavesDeDatos, (institucionId, version), () =>
        {
            // Si la institución todavía no tiene claves se crean aquí (primer uso) y se vuelve a buscar la versión.
            var fila = repositorio.Obtener(institucionId, version)
                ?? (ObtenerOCrearActiva(institucionId).Version == version ? repositorio.Obtener(institucionId, version) : null)
                ?? throw new KeyNotFoundException($"No existe la versión {version} de la clave de datos de la institución.");
            return envoltura.Desenvolver(fila.DekEnvuelta, DatosAsociados(institucionId, "datos", version));
        });
    }

    public byte[] ObtenerClaveDeIndice(Guid institucionId)
    {
        if (institucionId == Guid.Empty)
        {
            return envoltura.ClaveDePlataforma("indice");
        }

        return DeLaCache(_clavesDeIndice, institucionId, () =>
        {
            var activa = ObtenerOCrearActiva(institucionId);
            return envoltura.Desenvolver(activa.ClaveIndiceEnvuelta, DatosAsociados(institucionId, "indice", activa.Version));
        });
    }

    private ClaveInstitucion ObtenerOCrearActiva(Guid institucionId)
    {
        var existente = repositorio.ObtenerActiva(institucionId);
        if (existente is not null)
        {
            return existente;
        }

        var nueva = new ClaveInstitucion
        {
            InstitucionPropietariaId = institucionId,
            Version = 1,
            EsActiva = true,
            DekEnvuelta = envoltura.Envolver(RandomNumberGenerator.GetBytes(TamanoDeClave), DatosAsociados(institucionId, "datos", 1)),
            ClaveIndiceEnvuelta = envoltura.Envolver(RandomNumberGenerator.GetBytes(TamanoDeClave), DatosAsociados(institucionId, "indice", 1)),
            CreadaEn = reloj.AhoraUtc,
        };

        if (repositorio.Agregar(nueva))
        {
            return nueva;
        }

        // Otra solicitud creó las claves a la vez: se usan las que quedaron guardadas.
        return repositorio.ObtenerActiva(institucionId)
            ?? throw new InvalidOperationException("No se pudieron crear ni leer las claves de la institución.");
    }

    private TValor DeLaCache<TClave, TValor>(
        ConcurrentDictionary<TClave, Entrada<TValor>> cache, TClave clave, Func<TValor> cargar)
        where TClave : notnull
    {
        var ahora = reloj.AhoraUtc;
        if (cache.TryGetValue(clave, out var entrada) && entrada.ExpiraEn > ahora)
        {
            return entrada.Valor;
        }

        var valor = cargar();
        cache[clave] = new Entrada<TValor>(valor, ahora + VidaDeLaCache);
        return valor;
    }

    /// <summary>Datos asociados de una clave envuelta: la ligan a su institución, propósito y versión.</summary>
    private static byte[] DatosAsociados(Guid institucionId, string proposito, int version)
        => Encoding.UTF8.GetBytes($"{institucionId:N}|{proposito}|{version}");

    private sealed record Entrada<T>(T Valor, DateTimeOffset ExpiraEn);
}
