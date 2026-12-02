using System.Globalization;
using System.Security.Cryptography;
using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Documentos;

/// <summary>Formatos de documento que acepta el sistema (FR-209): solo PDF, JPEG y PNG.</summary>
public enum FormatoDeDocumento
{
    Pdf,
    Jpeg,
    Png,
}

/// <summary>Documento que pasó las reglas: formato detectado por la firma de bytes, tamaño y huella del contenido en claro.</summary>
public sealed record DocumentoValidado(FormatoDeDocumento Formato, long Tamano, string Sha256)
{
    /// <summary>Tipo de contenido que fija el servidor según el formato detectado, nunca el que declara quien sube el archivo.</summary>
    public string TipoDeContenido => Formato switch
    {
        FormatoDeDocumento.Pdf => "application/pdf",
        FormatoDeDocumento.Jpeg => "image/jpeg",
        _ => "image/png",
    };

    /// <summary>Valor de <c>adjuntos.tipo_contenido</c> (data-model.md): <c>pdf</c>, <c>jpeg</c> o <c>png</c>.</summary>
    public string TipoCorto => Formato switch
    {
        FormatoDeDocumento.Pdf => "pdf",
        FormatoDeDocumento.Jpeg => "jpeg",
        _ => "png",
    };
}

/// <summary>
/// Reglas de los documentos adjuntos (FR-209, FR-214, R-205, PA-05): el formato se decide por la firma de bytes (PDF
/// <c>%PDF-</c>, JPEG <c>FF D8 FF</c> y PNG <c>89 50 4E 47 0D 0A 1A 0A</c>), nunca por la extensión ni por el tipo declarado;
/// 5 MB por archivo y, por expediente, 10 archivos y 20 MB. La huella es el SHA-256 del contenido en claro, en hexadecimal en
/// minúsculas. Los códigos son los del contrato: <c>archivo_no_permitido</c> (415), <c>archivo_demasiado_grande</c> y
/// <c>limite_de_archivos</c> (413); los mensajes dicen el formato o el límite y qué hacer (RNF-16).
/// </summary>
public static class ReglasDeDocumentos
{
    /// <summary>Tamaño máximo de un archivo: 5 MB.</summary>
    public const long TamanoMaximoPorArchivo = 5_242_880;

    /// <summary>Número máximo de archivos de un expediente.</summary>
    public const int ArchivosMaximosPorExpediente = 10;

    /// <summary>Tamaño máximo de todos los archivos de un expediente: 20 MB.</summary>
    public const long TamanoMaximoPorExpediente = 20_971_520;

    private const string Permitidos = "Solo se aceptan archivos PDF, JPG o PNG.";

    private static ReadOnlySpan<byte> FirmaPdf => "%PDF-"u8;

    private static ReadOnlySpan<byte> FirmaJpeg => [0xFF, 0xD8, 0xFF];

    private static ReadOnlySpan<byte> FirmaPng => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Valida el contenido completo de un archivo y devuelve su formato, su tamaño y su huella.</summary>
    public static Resultado<DocumentoValidado> Validar(ReadOnlySpan<byte> contenido)
    {
        if (contenido.Length == 0)
        {
            return NoPermitido($"El archivo está vacío. {Permitidos} Elija otro archivo y vuelva a intentarlo.");
        }

        if (contenido.Length > TamanoMaximoPorArchivo)
        {
            return Resultado.Fallo<DocumentoValidado>(ErrorDeDominio.ContenidoDemasiadoGrande(
                "archivo_demasiado_grande", "El archivo supera el tamaño máximo de 5 MB. Reduzca su tamaño y vuelva a intentarlo."));
        }

        FormatoDeDocumento? formato = contenido.StartsWith(FirmaPdf) ? FormatoDeDocumento.Pdf
            : contenido.StartsWith(FirmaPng) ? FormatoDeDocumento.Png
            : contenido.StartsWith(FirmaJpeg) ? FormatoDeDocumento.Jpeg
            : null;
        if (formato is null)
        {
            return NoPermitido($"El archivo no tiene un formato permitido. {Permitidos} Elija otro archivo y vuelva a intentarlo.");
        }

        return Resultado.Exito(new DocumentoValidado(formato.Value, contenido.Length, Huella(contenido)));
    }

    /// <summary>
    /// Comprueba que un archivo nuevo cabe en el expediente (o en el borrador): como máximo 10 archivos y 20 MB en total. El
    /// mensaje dice el límite y cuánto queda disponible (escenario 16 de la historia 2).
    /// </summary>
    public static Resultado ComprobarCupo(int archivosActuales, long bytesActuales, long tamanoNuevo)
    {
        if (archivosActuales >= ArchivosMaximosPorExpediente)
        {
            return Resultado.Fallo(ErrorDeDominio.ContenidoDemasiadoGrande("limite_de_archivos",
                $"Ya adjuntó {ArchivosMaximosPorExpediente} archivos, que es el máximo por expediente. Quite uno antes de agregar otro."));
        }

        if (bytesActuales + tamanoNuevo > TamanoMaximoPorExpediente)
        {
            var disponibles = Math.Max(0, TamanoMaximoPorExpediente - bytesActuales);
            var mensaje = disponibles == 0
                ? "Los archivos ya suman 20 MB, que es el máximo por expediente. Quite un archivo antes de agregar otro."
                : $"Los archivos de un expediente pueden sumar como máximo 20 MB y quedan {EnMegabytes(disponibles)} disponibles. Adjunte un archivo más pequeño o quite uno.";
            return Resultado.Fallo(ErrorDeDominio.ContenidoDemasiadoGrande("limite_de_archivos", mensaje));
        }

        return Resultado.Exito();
    }

    /// <summary>SHA-256 del contenido en claro, en hexadecimal en minúsculas (64 caracteres).</summary>
    public static string Huella(ReadOnlySpan<byte> contenido) => Convert.ToHexStringLower(SHA256.HashData(contenido));

    private static Resultado<DocumentoValidado> NoPermitido(string mensaje)
        => Resultado.Fallo<DocumentoValidado>(ErrorDeDominio.TipoDeContenidoNoSoportado("archivo_no_permitido", mensaje));

    /// <summary>Megabytes con hasta un decimal redondeado hacia abajo y sin ceros de sobra (por ejemplo «2 MB»).</summary>
    private static string EnMegabytes(long bytes)
        => (Math.Floor(bytes / 1_048_576d * 10) / 10).ToString("0.#", CultureInfo.GetCultureInfo("es-PE")) + " MB";
}
