using System.Collections.Concurrent;
using System.Security.Cryptography;
using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Cifrado;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Proveedor de claves provisional (T026) para pruebas: la clave maestra (KEK) se genera al azar en cada ejecución
/// y vive solo en memoria; nunca se escribe en archivos, configuración ni repositorio. Las claves de datos y de
/// índice de cada institución se guardan envueltas con la KEK, como lo haría la tabla <c>claves_institucion</c>.
/// </summary>
public sealed class ProveedorDeClavesEnMemoria : IProveedorDeClaves
{
    private const int VersionUnica = 1;

    private readonly byte[] _claveMaestra = RandomNumberGenerator.GetBytes(32);
    private readonly ConcurrentDictionary<Guid, byte[]> _clavesDeDatosEnvueltas = new();
    private readonly ConcurrentDictionary<Guid, byte[]> _clavesDeIndiceEnvueltas = new();

    public int VersionActiva(Guid institucionId) => VersionUnica;

    public byte[] ObtenerClaveDeDatos(Guid institucionId, int version)
    {
        if (version != VersionUnica)
        {
            throw new KeyNotFoundException($"No existe la versión {version} de la clave de datos.");
        }

        return Desenvolver(institucionId, "datos", _clavesDeDatosEnvueltas);
    }

    public byte[] ObtenerClaveDeIndice(Guid institucionId)
        => Desenvolver(institucionId, "indice", _clavesDeIndiceEnvueltas);

    private byte[] Desenvolver(Guid institucionId, string proposito, ConcurrentDictionary<Guid, byte[]> almacen)
    {
        var aad = DatosAsociados(institucionId, proposito);
        var envuelta = almacen.GetOrAdd(institucionId,
            _ => SobreAesGcm.Cifrar(_claveMaestra, 0, RandomNumberGenerator.GetBytes(32), aad));
        return SobreAesGcm.Descifrar(_claveMaestra, envuelta, aad);
    }

    private static byte[] DatosAsociados(Guid institucionId, string proposito)
        => System.Text.Encoding.UTF8.GetBytes($"{institucionId:N}|{proposito}");
}
