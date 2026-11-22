using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using MesaPartes.Application.Puertos;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Índice ciego HMAC-SHA256 con la <b>clave de índice de la institución</b> del contexto (no hay clave global:
/// el mismo DNI produce índices distintos en instituciones distintas; la plataforma usa su propia clave). Permite
/// búsqueda exacta y unicidad por institución sin descifrar (R-05). Se codifica en base64url sin relleno para que
/// sea un nombre de usuario válido de Identity.
/// </summary>
public sealed class CalculadorDeIndiceCiego(IProveedorDeClaves claves, IContextoDeInstitucion contexto)
{
    /// <summary>DNI: solo dígitos.</summary>
    public string DeDni(string dni)
        => Calcular("dni", new string(dni.Where(char.IsAsciiDigit).ToArray()));

    /// <summary>Correo: minúsculas y sin espacios.</summary>
    public string DeCorreo(string correo)
        => Calcular("correo", correo.Trim().ToLowerInvariant());

    /// <summary>Índice de un valor arbitrario separado por dominio (por ejemplo, un código de recuperación).</summary>
    public string Calcular(string dominio, string valorNormalizado)
    {
        var clave = claves.ObtenerClaveDeIndice(contexto.IdDeClaves());
        var hash = HMACSHA256.HashData(clave, Encoding.UTF8.GetBytes($"{dominio}|{valorNormalizado}"));
        return Base64Url.EncodeToString(hash);
    }
}
