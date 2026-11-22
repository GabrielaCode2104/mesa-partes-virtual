using System.Security.Cryptography;
using System.Text;
using MesaPartes.Application.Puertos;
using Microsoft.AspNetCore.Identity;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// <see cref="ILookupNormalizer"/> que devuelve el índice ciego HMAC-SHA256 del valor normalizado, calculado con
/// la clave de índice de la institución ambiental. <c>NormalizedUserName</c> (DNI) y <c>NormalizedEmail</c> guardan
/// el índice, no el dato: permite búsqueda exacta y unicidad por institución sin descifrar (R-04, R-05).
/// </summary>
public sealed class NormalizadorCiego(IProveedorDeClaves claves) : ILookupNormalizer
{
    /// <summary>
    /// Prefijo (carácter de control, que los validadores de entrada rechazan) que identifica un índice ciego.
    /// <c>UserManager</c> vuelve a pasar los valores normalizados por <see cref="ILookupProtector"/> y busca cifrando
    /// el valor buscado, lo que exige un cifrado determinista; como el índice ya es un HMAC, el protector lo deja
    /// pasar sin cifrar al reconocer este prefijo. Hallazgo de T026 para T027.
    /// </summary>
    public const string Marca = "\u0001";

    public string? NormalizeName(string? name)
    {
        if (name is null)
        {
            return null;
        }

        var valor = name.Trim();
        // DNI: solo dígitos; cualquier otro nombre (por ejemplo, un rol) se compara sin distinguir mayúsculas.
        valor = valor.All(char.IsAsciiDigit) ? valor : valor.ToUpperInvariant();
        return Indice("nombre", valor);
    }

    public string? NormalizeEmail(string? email)
    {
        if (email is null)
        {
            return null;
        }

        return Indice("correo", email.Trim().ToLowerInvariant());
    }

    private string Indice(string dominio, string valor)
    {
        var clave = claves.ObtenerClaveDeIndice(InstitucionAmbiental.IdEfectivo);
        var hash = HMACSHA256.HashData(clave, Encoding.UTF8.GetBytes($"{dominio}|{valor}"));
        return Marca + Convert.ToBase64String(hash);
    }
}
