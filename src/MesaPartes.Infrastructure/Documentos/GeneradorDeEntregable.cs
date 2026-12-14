using MesaPartes.Application.Gestion;
using MesaPartes.Application.Puertos;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MesaPartes.Infrastructure.Documentos;

/// <summary>
/// Adaptador del entregable (T496, FR-316, FR-326, R-234): QuestPDF dibuja la hoja de firma como un PDF de una página con sus
/// fuentes incluidas, y PDFsharp 6.2.4 (MIT) importa las páginas del original y las de la hoja en un documento nuevo, con título e
/// idioma <c>es-PE</c>. El original no se modifica. Si el PDF no se puede abrir (cifrado, dañado) o la generación falla, lanza
/// <see cref="AlmacenamientoNoDisponibleException"/> sin datos del documento y la API responde <c>503</c>.
/// </summary>
public sealed class GeneradorDeEntregable : IGeneradorDeEntregable
{
    /// <summary>Idioma del documento (R-234).</summary>
    public const string Idioma = "es-PE";

    public Task<byte[]> GenerarAsync(ReadOnlyMemory<byte> original, EtiquetaDeFirmaVista etiqueta, string titulo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(etiqueta);
        ArgumentException.ThrowIfNullOrWhiteSpace(titulo);
        cancelacion.ThrowIfCancellationRequested();

        try
        {
            var hoja = HojaDeFirma(etiqueta, titulo);
            using var entrada = new MemoryStream(original.ToArray());
            using var documentoOriginal = PdfReader.Open(entrada, PdfDocumentOpenMode.Import);
            using var entradaHoja = new MemoryStream(hoja);
            using var documentoHoja = PdfReader.Open(entradaHoja, PdfDocumentOpenMode.Import);

            using var resultado = new PdfDocument();
            resultado.Info.Title = titulo;
            resultado.Internals.Catalog.Elements.SetString("/Lang", Idioma);
            foreach (var pagina in documentoOriginal.Pages)
            {
                resultado.AddPage(pagina);
            }

            foreach (var pagina in documentoHoja.Pages)
            {
                resultado.AddPage(pagina);
            }

            using var salida = new MemoryStream();
            resultado.Save(salida, false);
            return Task.FromResult(salida.ToArray());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // No se copia el mensaje: puede traer partes del documento. La API responde 503 sin más detalle.
            throw new AlmacenamientoNoDisponibleException("No se pudo generar el entregable.", ex);
        }
    }

    /// <summary>La hoja de firma de una página: la etiqueta de la firma (FR-326) y la leyenda de firma electrónica simple.</summary>
    private static byte[] HojaDeFirma(EtiquetaDeFirmaVista etiqueta, string titulo)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var decision = etiqueta.Resultado == Domain.Firmas.ResultadoDeFirma.Aprobado ? "Aprobado" : "Denegado";
        return Document.Create(documento =>
        {
            documento.Page(pagina =>
            {
                pagina.Size(PageSizes.A4);
                pagina.Margin(2, Unit.Centimetre);
                pagina.DefaultTextStyle(estilo => estilo.FontSize(11));
                pagina.Header().Text("Hoja de firma").FontSize(20).SemiBold();
                pagina.Content().PaddingVertical(1, Unit.Centimetre).Column(columna =>
                {
                    columna.Spacing(8);
                    columna.Item().Text(titulo).SemiBold();
                    columna.Item().Text(etiqueta.Texto).FontSize(13).SemiBold();
                    columna.Item().Text($"Firmado el {etiqueta.FechaYHora}.");
                    columna.Item().Text($"Resultado {decision}.");
                    columna.Item().Text($"SHA-256 del documento original {etiqueta.Sha256}.");
                    columna.Item().Text($"Código de verificación {etiqueta.CodigoDeVerificacion}.");
                });
                pagina.Footer().Text(etiqueta.Leyenda).Italic();
            });
        }).GeneratePdf();
    }
}
