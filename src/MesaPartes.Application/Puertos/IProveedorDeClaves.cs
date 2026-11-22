namespace MesaPartes.Application.Puertos;

/// <summary>
/// Entrega las claves de cifrado por institución (R-05). La clave maestra nunca sale de la implementación:
/// en producción vive en Key Vault y en desarrollo y pruebas se genera o se lee de User Secrets.
/// Código provisional de T026; se confirma o se ajusta en T027.
/// </summary>
public interface IProveedorDeClaves
{
    /// <summary>Versión activa de la clave de datos de la institución.</summary>
    int VersionActiva(Guid institucionId);

    /// <summary>Clave de datos AES-256 de la institución en la versión indicada.</summary>
    byte[] ObtenerClaveDeDatos(Guid institucionId, int version);

    /// <summary>Clave HMAC de 256 bits para los índices ciegos de la institución.</summary>
    byte[] ObtenerClaveDeIndice(Guid institucionId);
}
