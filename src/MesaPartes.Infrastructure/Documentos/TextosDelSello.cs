using MesaPartes.Application.Gestion;

namespace MesaPartes.Infrastructure.Documentos;

/// <summary>
/// Los textos del sello de firma del PDF entregable (T516, FR-327), escritos en un solo lugar para que ninguno termine en punto ni
/// lleve doble punto. La fecha y hora ya vienen escritas con «a. m.» o «p. m.» desde la etiqueta (FR-326), por eso el resultado
/// va después de la fecha y la línea termina en «Aprobado» o «Denegado». La huella de 64 caracteres se parte en dos líneas.
/// </summary>
public sealed record TextosDelSello(
    string Titulo, string Firmante, string CargoYArea, string FechaYResultado, string Codigo,
    string HuellaPrimeraLinea, string HuellaSegundaLinea, string Leyenda)
{
    /// <summary>Rótulo que va antes del código de verificación, en letra normal.</summary>
    public const string RotuloDelCodigo = "Código de verificación";

    /// <summary>Rótulo que va antes de la huella, en letra normal.</summary>
    public const string RotuloDeLaHuella = "SHA-256 del documento original";

    public static TextosDelSello De(EtiquetaDeFirmaVista etiqueta)
    {
        ArgumentNullException.ThrowIfNull(etiqueta);
        var decision = etiqueta.Resultado == Domain.Firmas.ResultadoDeFirma.Aprobado ? "Aprobado" : "Denegado";
        var huella = etiqueta.Sha256;
        var mitad = (huella.Length + 1) / 2;
        return new TextosDelSello(
            "Firmado electrónicamente",
            etiqueta.Firmante,
            $"{etiqueta.Cargo}, {etiqueta.Area}",
            $"{etiqueta.FechaYHora} · {decision}",
            etiqueta.CodigoDeVerificacion,
            huella[..mitad],
            huella[mitad..],
            etiqueta.Leyenda);
    }

    /// <summary>Todo lo que se escribe en el sello, rótulos incluidos, para comprobarlo sin abrir el PDF.</summary>
    public IReadOnlyList<string> Todos() =>
    [
        Titulo, Firmante, CargoYArea, FechaYResultado, RotuloDelCodigo, Codigo, RotuloDeLaHuella, HuellaPrimeraLinea, HuellaSegundaLinea, Leyenda,
    ];
}
