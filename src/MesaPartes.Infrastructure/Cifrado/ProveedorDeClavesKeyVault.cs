using System.Security.Cryptography;
using MesaPartes.Application.Puertos;

namespace MesaPartes.Infrastructure.Cifrado;

/// <summary>
/// Envoltura de claves con la KEK de una bóveda (<see cref="IBovedaDeClaves"/>: Azure Key Vault en producción, T047), que
/// reemplaza a <see cref="EnvolturaLocalDeClaveMaestra"/> fuera de desarrollo (R-05, P023).
/// </summary>
/// <remarks>
/// <para>
/// La KEK de Key Vault es una clave RSA que solo envuelve y desenvuelve: no entrega material para HKDF. Por eso las claves
/// de plataforma salen de una <b>semilla de plataforma</b> aleatoria de 256 bits guardada envuelta con la KEK, que se
/// desenvuelve una sola vez al construir el proveedor (al arrancar) y se usa como entrada de HKDF-SHA256 con las mismas
/// etiquetas que la versión local. Rotar la KEK solo vuelve a envolver la semilla: las claves de plataforma no cambian.
/// </para>
/// <para>
/// Como RSA-OAEP no admite datos asociados, cada clave se envuelve junto con el SHA-256 de sus datos asociados y se
/// verifica al desenvolver: una clave envuelta copiada a otra institución o propósito se rechaza.
/// </para>
/// </remarks>
public sealed class ProveedorDeClavesKeyVault : IEnvolturaDeClaveMaestra
{
    /// <summary>Tamaño de la semilla de plataforma: 256 bits.</summary>
    public const int TamanoDeSemilla = DerivacionDeClavesDePlataforma.Tamano;

    private const byte Formato = 1;
    private const int TamanoDeHuella = 32;

    private readonly IBovedaDeClaves _boveda;
    private readonly byte[] _semilla;

    /// <summary>
    /// Desenvuelve la semilla con la bóveda. Si está alterada, no se envolvió con esta KEK o no tiene 256 bits lanza una
    /// excepción y la aplicación no arranca: nunca se sigue con otra clave.
    /// </summary>
    public ProveedorDeClavesKeyVault(IBovedaDeClaves boveda, byte[] semillaEnvuelta)
    {
        ArgumentNullException.ThrowIfNull(boveda);
        ArgumentNullException.ThrowIfNull(semillaEnvuelta);

        var semilla = boveda.Desenvolver(semillaEnvuelta);
        if (semilla.Length != TamanoDeSemilla)
        {
            CryptographicOperations.ZeroMemory(semilla);
            throw new CryptographicException($"La semilla de plataforma desenvuelta debe tener {TamanoDeSemilla} bytes (256 bits).");
        }

        _boveda = boveda;
        _semilla = semilla;
    }

    /// <summary>
    /// Crea una semilla de plataforma aleatoria de 256 bits y la devuelve envuelta con la bóveda, lista para guardarla en el
    /// secreto <c>plataforma-semilla-envuelta</c> (T046). La semilla en claro no sale de este método.
    /// </summary>
    public static byte[] GenerarSemillaEnvuelta(IBovedaDeClaves boveda)
    {
        ArgumentNullException.ThrowIfNull(boveda);

        var semilla = RandomNumberGenerator.GetBytes(TamanoDeSemilla);
        try
        {
            return boveda.Envolver(semilla);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(semilla);
        }
    }

    public byte[] Envolver(byte[] clave, byte[] datosAsociados)
    {
        ArgumentNullException.ThrowIfNull(clave);
        ArgumentNullException.ThrowIfNull(datosAsociados);

        var contenido = new byte[1 + clave.Length + TamanoDeHuella];
        contenido[0] = Formato;
        clave.CopyTo(contenido, 1);
        SHA256.HashData(datosAsociados, contenido.AsSpan(1 + clave.Length));
        try
        {
            return _boveda.Envolver(contenido);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(contenido);
        }
    }

    public byte[] Desenvolver(byte[] envuelta, byte[] datosAsociados)
    {
        ArgumentNullException.ThrowIfNull(envuelta);
        ArgumentNullException.ThrowIfNull(datosAsociados);

        var contenido = _boveda.Desenvolver(envuelta);
        try
        {
            if (contenido.Length <= 1 + TamanoDeHuella || contenido[0] != Formato)
            {
                throw new CryptographicException("La clave envuelta tiene un formato no válido.");
            }

            var huellaEsperada = SHA256.HashData(datosAsociados);
            var huella = contenido.AsSpan(contenido.Length - TamanoDeHuella);
            if (!CryptographicOperations.FixedTimeEquals(huella, huellaEsperada))
            {
                throw new CryptographicException("Los datos asociados de la clave envuelta no coinciden.");
            }

            return contenido[1..^TamanoDeHuella];
        }
        finally
        {
            CryptographicOperations.ZeroMemory(contenido);
        }
    }

    public byte[] ClaveDePlataforma(string proposito) => DerivacionDeClavesDePlataforma.Derivar(_semilla, proposito);
}
