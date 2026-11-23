using System.Security.Cryptography;
using System.Text;

namespace MesaPartes.Application.Auditoria;

/// <summary>
/// Huella de origen de un evento de auditoría (R-12): HMAC-SHA256 de la dirección IP, truncado a 128 bits y en
/// hexadecimal, calculado con una clave de plataforma (<c>Auditoria:ClaveHuella</c>, distinta de las claves de cada
/// institución). La IP puede ser dato personal (Ley 29733), así que nunca se guarda: la huella solo permite correlacionar
/// intentos desde un mismo origen. Rotar la clave rompe esa correlación entre períodos, lo que se acepta.
/// </summary>
public sealed class HuellaDeOrigen
{
    private const int TamanoMinimoDeClave = 32;
    private const int LongitudEnHexadecimal = 32;

    private readonly byte[] _clave;

    public HuellaDeOrigen(byte[] clave)
    {
        ArgumentNullException.ThrowIfNull(clave);
        if (clave.Length < TamanoMinimoDeClave)
        {
            throw new ArgumentException(
                $"La clave de la huella de origen debe tener al menos {TamanoMinimoDeClave} bytes (256 bits).", nameof(clave));
        }

        _clave = (byte[])clave.Clone();
    }

    /// <summary>Calcula la huella de una dirección IP; determinista para la misma clave y la misma IP.</summary>
    public string Calcular(string direccionIp)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(direccionIp);
        var mac = HMACSHA256.HashData(_clave, Encoding.UTF8.GetBytes(direccionIp.Trim()));
        return Convert.ToHexStringLower(mac)[..LongitudEnHexadecimal];
    }
}
