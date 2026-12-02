using System.Security.Cryptography;
using System.Text;

namespace MesaPartes.Domain.Constancias;

/// <summary>
/// Código de verificación de una constancia (FR-244, R-206): 12 caracteres del alfabeto base32 de Crockford (sin I, L, O ni U),
/// es decir 60 bits tomados de un generador criptográfico, sin relación con el número del expediente ni con otros códigos. Se
/// guarda sin guiones y se muestra en tres grupos de cuatro (<c>K7QM-2XPA-H5TD</c>).
/// </summary>
public static class CodigoDeVerificacion
{
    /// <summary>Alfabeto base32 de Crockford.</summary>
    public const string Alfabeto = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    /// <summary>Largo del código, sin guiones.</summary>
    public const int Largo = 12;

    /// <summary>Genera un código nuevo con 60 bits de un generador criptográfico.</summary>
    public static string Generar()
    {
        Span<byte> aleatorios = stackalloc byte[8];
        RandomNumberGenerator.Fill(aleatorios);
        return Desde(aleatorios);
    }

    /// <summary>Forma el código con los primeros 60 bits de <paramref name="aleatorios"/> (al menos 8 bytes), 5 bits por carácter.</summary>
    public static string Desde(ReadOnlySpan<byte> aleatorios)
    {
        if (aleatorios.Length < 8)
        {
            throw new ArgumentException("Se necesitan al menos 8 bytes aleatorios.", nameof(aleatorios));
        }

        var bits = System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(aleatorios);
        Span<char> codigo = stackalloc char[Largo];
        for (var i = 0; i < Largo; i++)
        {
            codigo[i] = Alfabeto[(int)((bits >> (59 - (5 * i))) & 0x1F)];
        }

        return new string(codigo);
    }

    /// <summary>Muestra el código en tres grupos de cuatro separados por guiones.</summary>
    public static string Formatear(string codigo)
    {
        ArgumentNullException.ThrowIfNull(codigo);
        return $"{codigo[..4]}-{codigo[4..8]}-{codigo[8..]}";
    }

    /// <summary>
    /// Normaliza un código escrito por una persona: quita guiones y espacios, pasa a mayúsculas y lee I y L como 1 y O como 0
    /// (Crockford). Devuelve nulo si no queda un código de 12 caracteres del alfabeto.
    /// </summary>
    public static string? Normalizar(string? escrito)
    {
        if (string.IsNullOrWhiteSpace(escrito))
        {
            return null;
        }

        var limpio = new StringBuilder(Largo);
        foreach (var caracter in escrito)
        {
            if (caracter is '-' or ' ')
            {
                continue;
            }

            var mayuscula = char.ToUpperInvariant(caracter) switch
            {
                'I' or 'L' => '1',
                'O' => '0',
                var otro => otro,
            };
            if (!Alfabeto.Contains(mayuscula, StringComparison.Ordinal))
            {
                return null;
            }

            limpio.Append(mayuscula);
        }

        return limpio.Length == Largo ? limpio.ToString() : null;
    }
}
