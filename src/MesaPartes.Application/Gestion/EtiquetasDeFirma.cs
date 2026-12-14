using MesaPartes.Domain.Firmas;

namespace MesaPartes.Application.Gestion;

/// <summary>Nombre, cargo y área de una persona del personal tal como figuran en su cuenta (T495, FR-326).</summary>
public sealed record IdentidadDelPersonal(string Nombre, string Cargo, string Area);

/// <summary>
/// Etiqueta de la firma del director (esquema <c>EtiquetaDeFirma</c>, FR-326): <c>Texto</c> es «Firmado electrónicamente por
/// [nombre], [cargo], [área]» y el resto son los datos que la acompañan, tomados de lo congelado al firmar.
/// </summary>
public sealed record EtiquetaDeFirmaVista(
    string Texto, string Firmante, string Cargo, string Area, DateTimeOffset FirmadoEn, string FechaYHora, string Resultado,
    string Sha256, string CodigoDeVerificacion, string Leyenda);

/// <summary>
/// Único lugar donde se escribe la etiqueta de firma y la del visto bueno (T495, FR-326), para que el texto coincida en la
/// respuesta de firmar, la pantalla del director, la hoja de ruta, la constancia y la hoja de firma del PDF.
/// </summary>
public static class EtiquetasDeFirma
{
    /// <summary>Leyenda de la hoja de firma (FR-247, FR-326).</summary>
    public const string Leyenda = "Firma electrónica simple. No es firma digital con certificado acreditado";

    /// <summary>La etiqueta de una firma ya guardada, con lo que quedó congelado al firmar; nula si la firma es anterior a T495.</summary>
    public static EtiquetaDeFirmaVista? Firmada(Firma firma)
    {
        ArgumentNullException.ThrowIfNull(firma);
        return firma.FirmanteNombre.Length == 0
            ? null
            : new EtiquetaDeFirmaVista(
                $"Firmado electrónicamente por {firma.FirmanteNombre}, {firma.FirmanteCargo}, {firma.AreaNombre}", firma.FirmanteNombre,
                firma.FirmanteCargo, firma.AreaNombre, firma.FirmadoEn, Compartido.FormatoDeFechas.FechaYHora(firma.FirmadoEn),
                firma.Resultado, firma.Sha256, firma.CodigoDeVerificacion, Leyenda);
    }

    /// <summary>
    /// La etiqueta en una sola frase, para la constancia y la hoja de firma: «Firmado electrónicamente por [nombre], [cargo], [área],
    /// el dd/mm/aaaa h:mm a. m., con resultado [Aprobado o Denegado], SHA-256 del original [huella] y código de verificación
    /// [código].» La fecha va en medio de la frase para que «a. m.» nunca lleve un punto de más.
    /// </summary>
    public static string Completa(EtiquetaDeFirmaVista etiqueta)
    {
        ArgumentNullException.ThrowIfNull(etiqueta);
        var decision = etiqueta.Resultado == ResultadoDeFirma.Aprobado ? "Aprobado" : "Denegado";
        return $"{etiqueta.Texto}, el {etiqueta.FechaYHora}, con resultado {decision}, SHA-256 del original {etiqueta.Sha256} "
            + $"y código de verificación {etiqueta.CodigoDeVerificacion}.";
    }

    /// <summary>«Visto bueno de [nombre], [cargo], [área]», sin la palabra «Firmado», huella ni código.</summary>
    public static string VistoBueno(string nombre, string cargo, string area) => $"Visto bueno de {nombre}, {cargo}, {area}";
}
