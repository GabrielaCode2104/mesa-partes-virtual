using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace MesaPartes.Api.IntegrationTests.Gestion;

/// <summary>
/// PDF real de una página para las pruebas que llegan hasta notificar (T496): el entregable se arma con PDFsharp, que no abre los
/// bytes sueltos que empiezan con <c>%PDF-</c>. Se genera una sola vez con QuestPDF, que ya usa Infrastructure.
/// </summary>
internal static class PdfDePrueba
{
    /// <summary>El documento de respuesta de «certificado de estudios».</summary>
    public static readonly byte[] Certificado = Crear("Certificado de estudios");

    private static byte[] Crear(string texto)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        return Document.Create(documento => documento.Page(pagina => pagina.Content().Text(texto))).GeneratePdf();
    }
}
