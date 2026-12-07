using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Documentos;

namespace MesaPartes.Domain.Firmas;

/// <summary>Resultado de la decisión del director (data-model.md <c>firmas.resultado</c>).</summary>
public static class ResultadoDeFirma
{
    public const string Aprobado = "aprobado";
    public const string Denegado = "denegado";
}

/// <summary>Documento de respuesta vigente que se firma, con su contenido en claro para recalcular la huella (R-211).</summary>
public sealed record DocumentoAFirmar(Adjunto Adjunto, byte[] Contenido);

/// <summary>Resultado de comprobar una firma contra el documento guardado (escenario 9 de la historia 6, FR-246).</summary>
public sealed record VerificacionDeFirma(bool DocumentoIntegro, string Sha256Actual);

/// <summary>
/// Firma electrónica simple (FR-246, FR-247, R-211; data-model.md <c>firmas.*</c>): quién aprobó o denegó, cuándo, el resultado y
/// el SHA-256 del documento de respuesta vigente recalculado al firmar. De solo inserción: devolver para corregir deja la firma
/// anterior y una nueva decisión crea otra. No es firma digital con certificado acreditado.
/// </summary>
public sealed class Firma : IPerteneceAInstitucion
{
    private Firma()
    {
    }

    public Guid Id { get; private set; }

    public Guid InstitucionId { get; private set; }

    public Guid ExpedienteId { get; private set; }

    /// <summary>Documento de respuesta firmado.</summary>
    public Guid AdjuntoId { get; private set; }

    public Guid FirmanteId { get; private set; }

    /// <summary><c>aprobado</c> o <c>denegado</c>.</summary>
    public string Resultado { get; private set; } = string.Empty;

    /// <summary>Motivo de la denegación en claro; no se guarda así (Infrastructure lo cifra en <see cref="MotivoCifrado"/>).</summary>
    public string? Motivo { get; private set; }

    /// <summary>Motivo cifrado, tal como se guarda (data-model.md <c>firmas.motivo</c> [C]); vacío si se aprobó.</summary>
    public byte[]? MotivoCifrado { get; private set; }

    /// <summary>SHA-256 del documento recalculado al firmar, en hexadecimal en minúsculas.</summary>
    public string Sha256 { get; private set; } = string.Empty;

    public DateTimeOffset FirmadoEn { get; private set; }

    /// <summary>Recalcula la huella del documento guardado y la compara con la firmada.</summary>
    public VerificacionDeFirma Verificar(byte[] contenidoGuardado)
    {
        ArgumentNullException.ThrowIfNull(contenidoGuardado);
        var actual = ReglasDeDocumentos.Huella(contenidoGuardado);
        return new VerificacionDeFirma(string.Equals(actual, Sha256, StringComparison.Ordinal), actual);
    }

    /// <summary>
    /// Firma el documento con la huella de su contenido en este momento, nunca la que el adjunto guardó al subirse (escenario 4
    /// de la historia 6). Solo un documento de respuesta del mismo expediente; lo demás es un error de quien llama.
    /// </summary>
    internal static Firma Registrar(
        Guid institucionId, Guid expedienteId, DocumentoAFirmar documento, Guid firmanteId, string resultado, string? motivo,
        DateTimeOffset firmadoEn)
    {
        ArgumentNullException.ThrowIfNull(documento);
        if (documento.Adjunto.Rol != RolDeAdjunto.Respuesta)
        {
            throw new ArgumentException("Solo se firma un documento de respuesta.", nameof(documento));
        }

        if (documento.Adjunto.ExpedienteId != expedienteId)
        {
            throw new ArgumentException("El documento de respuesta es de otro expediente.", nameof(documento));
        }

        return new Firma
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = institucionId,
            ExpedienteId = expedienteId,
            AdjuntoId = documento.Adjunto.Id,
            FirmanteId = firmanteId,
            Resultado = resultado,
            Motivo = motivo,
            Sha256 = ReglasDeDocumentos.Huella(documento.Contenido),
            FirmadoEn = firmadoEn,
        };
    }
}
