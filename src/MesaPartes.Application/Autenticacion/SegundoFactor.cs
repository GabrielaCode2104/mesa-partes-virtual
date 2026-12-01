using System.Security.Cryptography;
using System.Text;

namespace MesaPartes.Application.Autenticacion;

/// <summary>Base32 de RFC 4648 (alfabeto <c>A-Z2-7</c>) sin relleno, el formato de las claves de las aplicaciones autenticadoras.</summary>
public static class Base32
{
    private const string Alfabeto = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string Codificar(ReadOnlySpan<byte> datos)
    {
        var resultado = new StringBuilder((datos.Length * 8 + 4) / 5);
        var buffer = 0;
        var bits = 0;
        foreach (var octeto in datos)
        {
            buffer = (buffer << 8) | octeto;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                resultado.Append(Alfabeto[(buffer >> bits) & 0x1F]);
            }
        }

        if (bits > 0)
        {
            resultado.Append(Alfabeto[(buffer << (5 - bits)) & 0x1F]);
        }

        return resultado.ToString();
    }

    /// <summary>Decodifica ignorando espacios, guiones, relleno y mayúsculas; lanza <see cref="FormatException"/> si hay otro carácter.</summary>
    public static byte[] Decodificar(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var resultado = new List<byte>();
        var buffer = 0;
        var bits = 0;
        foreach (var caracter in texto.ToUpperInvariant())
        {
            if (caracter is ' ' or '-' or '=')
            {
                continue;
            }

            var valor = Alfabeto.IndexOf(caracter, StringComparison.Ordinal);
            if (valor < 0)
            {
                throw new FormatException("La clave contiene un carácter que no es base32.");
            }

            buffer = (buffer << 5) | valor;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                resultado.Add((byte)((buffer >> bits) & 0xFF));
            }
        }

        return [.. resultado];
    }
}

/// <summary>
/// TOTP de RFC 6238 (HMAC-SHA1, pasos de 30 s, 6 dígitos) con rechazo del reuso (T063, P018, FR-023): <see cref="Validar"/>
/// solo acepta un paso de tiempo mayor que el último aceptado, así que el mismo código no vale dos veces ni uno anterior.
/// </summary>
public static class Totp
{
    public const int PasoEnSegundos = 30;

    public const int Digitos = 6;

    /// <summary>Pasos de tolerancia hacia cada lado por diferencia de reloj entre el servidor y el teléfono.</summary>
    public const int Tolerancia = 1;

    public static long PasoDe(DateTimeOffset instante) => instante.ToUnixTimeSeconds() / PasoEnSegundos;

    /// <summary>Código de un paso de tiempo.</summary>
    public static string Calcular(byte[] clave, long paso)
    {
        ArgumentNullException.ThrowIfNull(clave);
        Span<byte> contador = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(contador, paso);

#pragma warning disable CA5350 // RFC 6238 y las aplicaciones autenticadoras exigen HMAC-SHA1 para el TOTP.
        var hash = HMACSHA1.HashData(clave, contador);
#pragma warning restore CA5350
        var desplazamiento = hash[^1] & 0x0F;
        var numero = ((hash[desplazamiento] & 0x7F) << 24) | (hash[desplazamiento + 1] << 16)
                     | (hash[desplazamiento + 2] << 8) | hash[desplazamiento + 3];
        return (numero % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Devuelve el paso de tiempo del código si es correcto y posterior a <paramref name="ultimoPasoAceptado"/>; si no,
    /// <c>null</c>. Compara en tiempo constante.
    /// </summary>
    public static long? Validar(string claveBase32, string? codigo, DateTimeOffset ahora, long? ultimoPasoAceptado)
    {
        if (codigo is null || codigo.Length != Digitos || !codigo.All(char.IsAsciiDigit))
        {
            return null;
        }

        var clave = Base32.Decodificar(claveBase32);
        var esperado = Encoding.ASCII.GetBytes(codigo);
        var actual = PasoDe(ahora);
        long? aceptado = null;
        // Se recorren todos los pasos sin cortar al primer acierto para no revelar cuál coincidió por el tiempo.
        for (var paso = actual - Tolerancia; paso <= actual + Tolerancia; paso++)
        {
            var coincide = CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Calcular(clave, paso)), esperado);
            if (coincide && (ultimoPasoAceptado is null || paso > ultimoPasoAceptado))
            {
                aceptado = paso;
            }
        }

        return aceptado;
    }
}

/// <summary>
/// Códigos de recuperación propios (T063, R-07): 10 códigos de 16 caracteres en base32 (80 bits) con un guion en medio,
/// generados con <see cref="RandomNumberGenerator"/>. Se guardan como índice HMAC y se canjean una sola vez.
/// </summary>
public static class CodigosDeRecuperacion
{
    public const int Cantidad = 10;

    public static IReadOnlyList<string> Generar()
    {
        var codigos = new HashSet<string>(StringComparer.Ordinal);
        while (codigos.Count < Cantidad)
        {
            var texto = Base32.Codificar(RandomNumberGenerator.GetBytes(10)); // 80 bits = 16 caracteres
            codigos.Add($"{texto[..8]}-{texto[8..]}");
        }

        return [.. codigos];
    }

    /// <summary>
    /// Canje de un solo uso (FR-023): devuelve los códigos que quedan sin el canjeado, o <c>null</c> si el índice no está entre los
    /// almacenados (código inventado o ya usado). No modifica la lista recibida.
    /// </summary>
    public static IReadOnlyList<string>? Consumir(IReadOnlyList<string> almacenados, string indice)
    {
        ArgumentNullException.ThrowIfNull(almacenados);
        ArgumentNullException.ThrowIfNull(indice);
        var posicion = -1;
        for (var i = 0; i < almacenados.Count; i++)
        {
            if (string.Equals(almacenados[i], indice, StringComparison.Ordinal))
            {
                posicion = i;
                break;
            }
        }

        return posicion < 0 ? null : [.. almacenados.Where((_, i) => i != posicion)];
    }

    /// <summary>Mayúsculas, sin guion ni espacios: la forma en que se calcula el índice al guardar y al canjear.</summary>
    public static string Normalizar(string codigo)
    {
        ArgumentNullException.ThrowIfNull(codigo);
        return new string(codigo.Where(c => c is not ('-' or ' ')).ToArray()).ToUpperInvariant();
    }
}
