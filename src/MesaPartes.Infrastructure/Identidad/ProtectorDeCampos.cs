using System.Globalization;
using System.Text;
using MesaPartes.Application.Puertos;
using Microsoft.AspNetCore.Identity;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// <see cref="ILookupProtector"/> que cifra con AES-256-GCM los campos marcados con <c>[ProtectedPersonalData]</c>
/// y los valores de tokens (clave del autenticador y códigos de recuperación). Usa la clave de datos de la
/// institución ambiental y la ata al valor con los datos asociados. Limitación: la interfaz no entrega tabla,
/// columna ni fila, así que los datos asociados son solo la institución (R-05 pedía <c>institucion|tabla|columna|fila</c>).
/// </summary>
public sealed class ProtectorDeCampos(IProveedorDeClaves claves) : ILookupProtector
{
    public string? Protect(string keyId, string? data)
    {
        if (data is null)
        {
            return null;
        }

        if (data.StartsWith(NormalizadorCiego.Marca, StringComparison.Ordinal))
        {
            return data; // Índice ciego ya calculado con HMAC: no se vuelve a cifrar para poder buscarlo.
        }

        var institucionId = InstitucionAmbiental.IdEfectivo;
        var clave = claves.ObtenerClaveDeDatos(institucionId, int.Parse(keyId, CultureInfo.InvariantCulture));
        var sobre = SobreAesGcm.Cifrar(clave, Encoding.UTF8.GetBytes(data), DatosAsociados(institucionId));
        return Convert.ToBase64String(sobre);
    }

    public string? Unprotect(string keyId, string? data)
    {
        if (data is null)
        {
            return null;
        }

        if (data.StartsWith(NormalizadorCiego.Marca, StringComparison.Ordinal))
        {
            return data;
        }

        var institucionId = InstitucionAmbiental.IdEfectivo;
        var clave = claves.ObtenerClaveDeDatos(institucionId, int.Parse(keyId, CultureInfo.InvariantCulture));
        var texto = SobreAesGcm.Descifrar(clave, Convert.FromBase64String(data), DatosAsociados(institucionId));
        return Encoding.UTF8.GetString(texto);
    }

    private static byte[] DatosAsociados(Guid institucionId) => Encoding.UTF8.GetBytes(institucionId.ToString("N"));
}

/// <summary>Anillo de claves de Identity: expone la versión activa de la clave de datos (en la prueba, la 1).</summary>
public sealed class LlaveroDeClaves : ILookupProtectorKeyRing
{
    private const string Version = "1";

    public string this[string keyId] => keyId == Version
        ? Version
        : throw new KeyNotFoundException($"No existe la clave {keyId}.");

    public string CurrentKeyId => Version;

    public IEnumerable<string> GetAllKeyIds() => [Version];
}
