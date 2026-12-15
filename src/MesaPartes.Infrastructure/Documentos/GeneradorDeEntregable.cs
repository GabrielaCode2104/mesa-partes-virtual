using MesaPartes.Application.Gestion;
using MesaPartes.Application.Puertos;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace MesaPartes.Infrastructure.Documentos;

/// <summary>
/// Adaptador del entregable (T496, T516, FR-316, FR-326, FR-327, R-234, R-235): PDFsharp 6.2.4 (MIT) abre el original en memoria y
/// estampa el sello de firma, que QuestPDF dibuja (<see cref="SelloDeFirma"/>), sobre la última página, en el margen inferior. Antes
/// mide el espacio libre (<see cref="MedidorDeContenido"/>): si el sello no cabe sin tapar contenido, agrega una página final solo con
/// el sello y el nombre de la institución como encabezado. El documento resultante lleva título e idioma <c>es-PE</c>. El original
/// no se modifica: se trabaja sobre una copia. Si el PDF no se puede abrir (cifrado, dañado) o la generación falla, lanza
/// <see cref="AlmacenamientoNoDisponibleException"/> sin datos del documento y la API responde <c>503</c>.
/// </summary>
public sealed class GeneradorDeEntregable : IGeneradorDeEntregable
{
    /// <summary>Idioma del documento (R-234).</summary>
    public const string Idioma = "es-PE";

    public Task<byte[]> GenerarAsync(
        ReadOnlyMemory<byte> original, EtiquetaDeFirmaVista etiqueta, string titulo, string nombreDeLaInstitucion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(etiqueta);
        ArgumentException.ThrowIfNullOrWhiteSpace(titulo);
        ArgumentException.ThrowIfNullOrWhiteSpace(nombreDeLaInstitucion);
        cancelacion.ThrowIfCancellationRequested();

        try
        {
            var textos = TextosDelSello.De(etiqueta);
            using var entrada = new MemoryStream(original.ToArray());
            using var documento = PdfReader.Open(entrada, PdfDocumentOpenMode.Modify);
            documento.Info.Title = titulo;
            documento.Internals.Catalog.Elements.SetString("/Lang", Idioma);

            var ultima = documento.Pages[documento.PageCount - 1];
            var ancho = ultima.Width.Point;
            var anchoDelSello = (float)(ancho - (2 * SelloDeFirma.MargenLateral));
            var necesario = SelloDeFirma.Alto + SelloDeFirma.MargenInferior + SelloDeFirma.Holgura;
            if (anchoDelSello > 0 && MedidorDeContenido.EspacioLibreAbajo(ultima) >= necesario)
            {
                Estampar(ultima, SelloDeFirma.SoloElSello(textos, anchoDelSello), ancho, anchoDelSello);
            }
            else
            {
                AgregarPaginaFinal(documento, SelloDeFirma.PaginaFinal(textos, nombreDeLaInstitucion, (float)ancho, (float)ultima.Height.Point));
            }

            using var salida = new MemoryStream();
            documento.Save(salida, false);
            return Task.FromResult(salida.ToArray());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // No se copia el mensaje: puede traer partes del documento. La API responde 503 sin más detalle.
            throw new AlmacenamientoNoDisponibleException("No se pudo generar el entregable.", ex);
        }
    }

    /// <summary>Estampa el sello en el margen inferior de la página, sin tocar lo que ya se dibujó en ella.</summary>
    private static void Estampar(PdfPage pagina, byte[] sello, double ancho, double anchoDelSello)
    {
        using var flujo = new MemoryStream(sello);
        using var forma = XPdfForm.FromStream(flujo);
        using var dibujo = XGraphics.FromPdfPage(pagina, XGraphicsPdfPageOptions.Append);
        var arriba = pagina.Height.Point - SelloDeFirma.MargenInferior - SelloDeFirma.Alto;
        dibujo.DrawImage(forma, SelloDeFirma.MargenLateral, arriba, anchoDelSello, SelloDeFirma.Alto);
    }

    private static void AgregarPaginaFinal(PdfDocument documento, byte[] paginaFinal)
    {
        using var flujo = new MemoryStream(paginaFinal);
        using var importado = PdfReader.Open(flujo, PdfDocumentOpenMode.Import);
        documento.AddPage(importado.Pages[0]);
    }
}
