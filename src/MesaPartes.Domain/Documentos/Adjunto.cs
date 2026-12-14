using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Documentos;

/// <summary>Para qué se adjuntó un documento (data-model.md <c>adjuntos.rol</c>).</summary>
public static class RolDeAdjunto
{
    public const string Requisito = "requisito";
    public const string Subsanacion = "subsanacion";
    public const string Respuesta = "respuesta";

    /// <summary>Documento complementario de una oficina (enmienda 32, FR-309): viaja con el expediente y no se entrega al administrado.</summary>
    public const string Interno = "interno";
}

/// <summary>
/// Documento adjunto (FR-209, FR-214, R-205; data-model.md <c>adjuntos.*</c>): pertenece a un borrador o a un expediente, nunca a
/// los dos. Guarda el formato detectado por la firma de bytes, el tamaño, la huella del contenido en claro y la clave del objeto
/// cifrado en el almacén, que no contiene datos personales. El nombre original puede tener el nombre de una persona: viaja en
/// claro en <see cref="NombreOriginalEnClaro"/> (no se mapea) e Infrastructure lo cifra en <see cref="NombreOriginal"/>.
/// </summary>
public class Adjunto : IPerteneceAInstitucion
{
    /// <summary>Largo máximo del nombre original.</summary>
    public const int NombreOriginalMaximo = 255;

    public Guid Id { get; set; }

    public Guid InstitucionId { get; set; }

    public Guid? BorradorId { get; set; }

    public Guid? ExpedienteId { get; set; }

    public string Rol { get; set; } = string.Empty;

    /// <summary>Requisito del trámite (congelado) al que responde, si es un adjunto de requisito.</summary>
    public Guid? RequisitoId { get; set; }

    /// <summary>Nombre original cifrado.</summary>
    public byte[] NombreOriginal { get; set; } = [];

    /// <summary>Nombre original en claro; no se guarda así.</summary>
    public string? NombreOriginalEnClaro { get; set; }

    /// <summary><c>pdf</c>, <c>jpeg</c> o <c>png</c>, según la firma de bytes.</summary>
    public string TipoContenido { get; set; } = string.Empty;

    public long TamanoBytes { get; set; }

    /// <summary>SHA-256 del contenido en claro, en hexadecimal.</summary>
    public string Sha256 { get; set; } = string.Empty;

    /// <summary>Clave del objeto cifrado en el almacén de documentos.</summary>
    public string ClaveObjeto { get; set; } = string.Empty;

    public DateTimeOffset SubidoEn { get; set; }

    /// <summary>Área de la oficina que subió un documento interno (enmienda 32, FR-311); nula en los demás roles.</summary>
    public Guid? AreaId { get; set; }

    /// <summary>Persona que subió un documento interno (enmienda 32, FR-311); nula en los demás roles.</summary>
    public Guid? SubidoPorId { get; set; }

    /// <summary>
    /// Documento complementario interno de una oficina (enmienda 32, FR-309, FR-311), de solo inserción: PDF, JPEG o PNG como los
    /// requisitos. Viaja con el expediente, no se entrega al administrado y guarda el área y la persona que lo subió.
    /// </summary>
    public static Adjunto DeInterno(
        Guid institucionId, Guid expedienteId, string? nombreOriginal, DocumentoValidado documento, Guid areaId, Guid subidoPorId,
        DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(documento);
        var id = Guid.CreateVersion7();
        return new Adjunto
        {
            Id = id,
            InstitucionId = institucionId,
            ExpedienteId = expedienteId,
            Rol = RolDeAdjunto.Interno,
            NombreOriginalEnClaro = LimpiarNombre(nombreOriginal, documento),
            TipoContenido = documento.TipoCorto,
            TamanoBytes = documento.Tamano,
            Sha256 = documento.Sha256,
            ClaveObjeto = $"instituciones/{institucionId:D}/expedientes/{expedienteId:D}/{id:D}",
            SubidoEn = ahora,
            AreaId = areaId,
            SubidoPorId = subidoPorId,
        };
    }

    /// <summary>Adjunto de requisito subido a un borrador de presentación.</summary>
    public static Adjunto DeBorrador(
        Guid institucionId, Guid borradorId, Guid requisitoId, string? nombreOriginal, DocumentoValidado documento, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(documento);
        var id = Guid.CreateVersion7();
        return new Adjunto
        {
            Id = id,
            InstitucionId = institucionId,
            BorradorId = borradorId,
            Rol = RolDeAdjunto.Requisito,
            RequisitoId = requisitoId,
            NombreOriginalEnClaro = LimpiarNombre(nombreOriginal, documento),
            TipoContenido = documento.TipoCorto,
            TamanoBytes = documento.Tamano,
            Sha256 = documento.Sha256,
            ClaveObjeto = $"instituciones/{institucionId:D}/borradores/{borradorId:D}/{id:D}",
            SubidoEn = ahora,
        };
    }

    /// <summary>
    /// Documento de respuesta del expediente (FR-239), de solo inserción: un reemplazo crea otro adjunto. Solo PDF; el formato lo
    /// comprueba quien lo crea con la firma de bytes.
    /// </summary>
    public static Adjunto DeRespuesta(
        Guid institucionId, Guid expedienteId, string? nombreOriginal, DocumentoValidado documento, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(documento);
        if (documento.Formato != FormatoDeDocumento.Pdf)
        {
            throw new ArgumentException("El documento de respuesta debe ser PDF.", nameof(documento));
        }

        var id = Guid.CreateVersion7();
        return new Adjunto
        {
            Id = id,
            InstitucionId = institucionId,
            ExpedienteId = expedienteId,
            Rol = RolDeAdjunto.Respuesta,
            NombreOriginalEnClaro = LimpiarNombre(nombreOriginal, documento),
            TipoContenido = documento.TipoCorto,
            TamanoBytes = documento.Tamano,
            Sha256 = documento.Sha256,
            ClaveObjeto = $"instituciones/{institucionId:D}/expedientes/{expedienteId:D}/{id:D}",
            SubidoEn = ahora,
        };
    }

    /// <summary>
    /// Documento corregido que el solicitante sube a su expediente observado (FR-231), de solo inserción: PDF, JPEG o PNG, como los
    /// requisitos. Responde al requisito observado que corrige (enmienda 19, FR-292); sin requisito solo si la observación no
    /// pide documentos.
    /// </summary>
    public static Adjunto DeSubsanacion(
        Guid institucionId, Guid expedienteId, Guid? requisitoId, string? nombreOriginal, DocumentoValidado documento, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(documento);
        var id = Guid.CreateVersion7();
        return new Adjunto
        {
            Id = id,
            InstitucionId = institucionId,
            ExpedienteId = expedienteId,
            Rol = RolDeAdjunto.Subsanacion,
            RequisitoId = requisitoId,
            NombreOriginalEnClaro = LimpiarNombre(nombreOriginal, documento),
            TipoContenido = documento.TipoCorto,
            TamanoBytes = documento.Tamano,
            Sha256 = documento.Sha256,
            ClaveObjeto = $"instituciones/{institucionId:D}/expedientes/{expedienteId:D}/{id:D}",
            SubidoEn = ahora,
        };
    }

    /// <summary>Al presentarse, el adjunto deja el borrador y pasa al expediente; solo una vez.</summary>
    public void PasarAlExpediente(Guid expedienteId)
    {
        if (ExpedienteId is not null || BorradorId is null)
        {
            throw new InvalidOperationException("El adjunto ya pertenece a un expediente.");
        }

        ExpedienteId = expedienteId;
        BorradorId = null;
    }

    /// <summary>Deja solo el nombre del archivo (sin carpetas), recortado; si no queda nada, uno genérico con la extensión del formato.</summary>
    private static string LimpiarNombre(string? nombre, DocumentoValidado documento)
    {
        var soloArchivo = (nombre ?? string.Empty).Replace('\\', '/').Split('/')[^1].Trim();
        if (soloArchivo.Length == 0)
        {
            return $"documento.{(documento.Formato == FormatoDeDocumento.Jpeg ? "jpg" : documento.TipoCorto)}";
        }

        return soloArchivo.Length > NombreOriginalMaximo ? soloArchivo[..NombreOriginalMaximo] : soloArchivo;
    }
}
