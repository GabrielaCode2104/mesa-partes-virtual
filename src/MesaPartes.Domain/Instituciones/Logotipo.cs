using System.Buffers.Binary;
using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Instituciones;

/// <summary>Formatos de imagen permitidos para el logotipo (FR-006, P024). No se aceptan SVG.</summary>
public enum FormatoDeLogotipo
{
    Png,
    Jpeg,
    WebP,
}

/// <summary>Formato detectado de un logotipo válido, con sus dimensiones y su tamaño.</summary>
public sealed record InformacionDeLogotipo(FormatoDeLogotipo Formato, int Ancho, int Alto, long Tamano)
{
    /// <summary>Tipo de contenido que fija el servidor según el formato detectado, nunca el que declara quien sube el archivo.</summary>
    public string TipoDeContenido => Formato switch
    {
        FormatoDeLogotipo.Png => "image/png",
        FormatoDeLogotipo.Jpeg => "image/jpeg",
        _ => "image/webp",
    };

    /// <summary>Extensión que corresponde al formato detectado.</summary>
    public string Extension => Formato switch
    {
        FormatoDeLogotipo.Png => "png",
        FormatoDeLogotipo.Jpeg => "jpg",
        _ => "webp",
    };
}

/// <summary>
/// Reglas del logotipo de una institución (FR-006, R-09, P024): solo PNG, JPEG o WebP, de hasta 1 MB, identificados por su firma
/// de bytes (nunca por la extensión ni por el tipo de contenido declarados) y con las dimensiones leídas del encabezado de la
/// imagen, sin paquetes nuevos: PNG por el bloque <c>IHDR</c>, JPEG por el marcador <c>SOFn</c> y WebP por <c>VP8 </c>, <c>VP8L</c>
/// o <c>VP8X</c>. Las dimensiones deben ser de como máximo 1024 × 1024 y de proporción cuadrada o casi cuadrada (hasta 5:4).
/// Un SVG puede contener scripts, así que ninguna firma de texto se acepta.
/// </summary>
public static class Logotipo
{
    /// <summary>Tamaño máximo del archivo: 1 MB.</summary>
    public const long TamanoMaximo = 1_048_576;

    /// <summary>Lado máximo, en píxeles.</summary>
    public const int DimensionMaxima = 1024;

    /// <summary>Código del error de un archivo que supera <see cref="TamanoMaximo"/> (413).</summary>
    public const string CodigoDemasiadoGrande = "logotipo_demasiado_grande";

    /// <summary>Código del error de un archivo cuya firma no es PNG, JPEG ni WebP o cuyo encabezado está dañado (422).</summary>
    public const string CodigoFormatoInvalido = "logotipo_formato_invalido";

    /// <summary>Código del error de una imagen de más de <see cref="DimensionMaxima"/> píxeles de lado (422).</summary>
    public const string CodigoDimensionesInvalidas = "logotipo_dimensiones_invalidas";

    /// <summary>Código del error de una imagen más alargada que <see cref="ProporcionMaximaAncho"/> a <see cref="ProporcionMaximaAlto"/> (422).</summary>
    public const string CodigoProporcionInvalida = "logotipo_proporcion_invalida";

    /// <summary>Numerador de la proporción máxima admitida entre el lado mayor y el menor (5 a 4).</summary>
    public const int ProporcionMaximaAncho = 5;

    /// <summary>Denominador de la proporción máxima admitida entre el lado mayor y el menor (5 a 4).</summary>
    public const int ProporcionMaximaAlto = 4;

    private static ReadOnlySpan<byte> FirmaPng => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Valida el contenido completo del archivo. Errores: <c>logotipo_demasiado_grande</c> y <c>logotipo_invalido</c>.</summary>
    public static Resultado<InformacionDeLogotipo> Validar(ReadOnlySpan<byte> contenido)
    {
        if (contenido.Length > TamanoMaximo)
        {
            return Resultado.Fallo<InformacionDeLogotipo>(
                ErrorDeDominio.ContenidoDemasiadoGrande(CodigoDemasiadoGrande, MensajeDemasiadoGrande));
        }

        var detectado = Detectar(contenido);
        if (detectado is null)
        {
            return Rechazo(CodigoFormatoInvalido, "El logotipo debe ser una imagen PNG, JPEG o WebP. No se aceptan otros formatos, como SVG. Elija otra imagen.");
        }

        var (formato, ancho, alto) = detectado.Value;
        if (ancho <= 0 || alto <= 0)
        {
            return Rechazo(CodigoFormatoInvalido, "La imagen del logotipo está dañada o no indica sus dimensiones. Debe ser un archivo PNG, JPEG o WebP. Elija otra imagen.");
        }

        var medidas = new Dictionary<string, object> { ["ancho"] = ancho, ["alto"] = alto, ["tamano"] = contenido.Length };
        if (ancho > DimensionMaxima || alto > DimensionMaxima)
        {
            return Rechazo(
                CodigoDimensionesInvalidas,
                $"El logotipo mide {ancho} × {alto} píxeles y el máximo permitido es {DimensionMaxima} × {DimensionMaxima} píxeles. Elija una imagen más pequeña.",
                medidas);
        }

        // Proporción hasta 5 a 4 en cualquier sentido, con aritmética entera.
        if (Math.Max(ancho, alto) * (long)ProporcionMaximaAlto > Math.Min(ancho, alto) * (long)ProporcionMaximaAncho)
        {
            return Rechazo(
                CodigoProporcionInvalida,
                $"El logotipo mide {ancho} × {alto} píxeles. Debe ser cuadrado o casi cuadrado, con una proporción de hasta {ProporcionMaximaAncho} a {ProporcionMaximaAlto} entre su lado mayor y el menor. Elija otra imagen.",
                medidas);
        }

        return Resultado.Exito(new InformacionDeLogotipo(formato, ancho, alto, contenido.Length));
    }

    /// <summary>Mensaje del error de un archivo de más de 1 MB; lo usa también la API cuando decide el tamaño antes de leer el archivo.</summary>
    public const string MensajeDemasiadoGrande = "El logotipo no puede superar 1 MB. Elija una imagen más liviana.";

    private static Resultado<InformacionDeLogotipo> Rechazo(string codigo, string mensaje, IReadOnlyDictionary<string, object>? medidas = null)
    {
        var error = ErrorDeDominio.Validacion(codigo, mensaje);
        return Resultado.Fallo<InformacionDeLogotipo>(medidas is null ? error : error.ConExtensiones(medidas));
    }

    private static (FormatoDeLogotipo Formato, int Ancho, int Alto)? Detectar(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 12)
        {
            return null;
        }

        if (bytes.StartsWith(FirmaPng))
        {
            return LeerPng(bytes);
        }

        if (bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            return LeerJpeg(bytes);
        }

        if (bytes[..4].SequenceEqual("RIFF"u8) && bytes.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            return LeerWebP(bytes);
        }

        return null;
    }

    private static (FormatoDeLogotipo, int, int)? LeerPng(ReadOnlySpan<byte> bytes)
    {
        // Firma (8) + largo del bloque (4) + "IHDR" (4) + ancho (4) + alto (4).
        if (bytes.Length < 24 || !bytes.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            return null;
        }

        var ancho = BinaryPrimitives.ReadUInt32BigEndian(bytes[16..]);
        var alto = BinaryPrimitives.ReadUInt32BigEndian(bytes[20..]);
        return (FormatoDeLogotipo.Png, Limitar(ancho), Limitar(alto));
    }

    private static (FormatoDeLogotipo, int, int)? LeerJpeg(ReadOnlySpan<byte> bytes)
    {
        var posicion = 2;
        while (posicion + 4 <= bytes.Length)
        {
            if (bytes[posicion] != 0xFF)
            {
                return null;
            }

            var marcador = bytes[posicion + 1];
            if (marcador == 0xFF)
            {
                posicion++; // relleno antes de un marcador
                continue;
            }

            if (marcador is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7))
            {
                posicion += 2; // marcadores sin contenido
                continue;
            }

            if (marcador is 0xD9 or 0xDA)
            {
                return null; // fin de imagen o inicio de datos sin haber visto el cuadro
            }

            var largo = BinaryPrimitives.ReadUInt16BigEndian(bytes[(posicion + 2)..]);
            if (largo < 2)
            {
                return null;
            }

            // SOF0 a SOF15, salvo DHT (C4), JPG (C8) y DAC (CC), que no describen el cuadro.
            if (marcador is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                if (posicion + 9 > bytes.Length)
                {
                    return null;
                }

                var alto = BinaryPrimitives.ReadUInt16BigEndian(bytes[(posicion + 5)..]);
                var ancho = BinaryPrimitives.ReadUInt16BigEndian(bytes[(posicion + 7)..]);
                return (FormatoDeLogotipo.Jpeg, ancho, alto);
            }

            posicion += 2 + largo;
        }

        return null;
    }

    private static (FormatoDeLogotipo, int, int)? LeerWebP(ReadOnlySpan<byte> bytes)
    {
        var bloque = bytes.Slice(12, 4);
        if (bloque.SequenceEqual("VP8 "u8))
        {
            // Etiqueta de cuadro (3), código de inicio 9D 01 2A (3), ancho (2) y alto (2), con 14 bits cada uno.
            if (bytes.Length < 30 || bytes[23] != 0x9D || bytes[24] != 0x01 || bytes[25] != 0x2A)
            {
                return null;
            }

            return (FormatoDeLogotipo.WebP, BinaryPrimitives.ReadUInt16LittleEndian(bytes[26..]) & 0x3FFF,
                BinaryPrimitives.ReadUInt16LittleEndian(bytes[28..]) & 0x3FFF);
        }

        if (bloque.SequenceEqual("VP8L"u8))
        {
            // Firma 0x2F y 28 bits: ancho - 1 (14) y alto - 1 (14).
            if (bytes.Length < 25 || bytes[20] != 0x2F)
            {
                return null;
            }

            var empaquetado = BinaryPrimitives.ReadUInt32LittleEndian(bytes[21..]);
            return (FormatoDeLogotipo.WebP, (int)(empaquetado & 0x3FFF) + 1, (int)((empaquetado >> 14) & 0x3FFF) + 1);
        }

        if (bloque.SequenceEqual("VP8X"u8))
        {
            // Indicadores y reservado (4), ancho - 1 (3) y alto - 1 (3), en 24 bits cada uno.
            if (bytes.Length < 30)
            {
                return null;
            }

            var ancho = bytes[24] | (bytes[25] << 8) | (bytes[26] << 16);
            var alto = bytes[27] | (bytes[28] << 8) | (bytes[29] << 16);
            return (FormatoDeLogotipo.WebP, ancho + 1, alto + 1);
        }

        return null;
    }

    private static int Limitar(uint valor) => valor > int.MaxValue ? int.MaxValue : (int)valor;
}
