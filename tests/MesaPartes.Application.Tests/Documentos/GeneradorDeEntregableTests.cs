using System.Text;
using MesaPartes.Application.Gestion;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Firmas;
using MesaPartes.Infrastructure.Documentos;
using PdfSharp.Pdf.IO;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace MesaPartes.Application.Tests.Documentos;

/// <summary>
/// T496 (FR-316, FR-326, R-234): el adaptador del entregable une las páginas del original con la hoja de firma. El original no
/// se modifica y el resultado lleva título e idioma <c>es-PE</c>. Un PDF que no se puede abrir no produce nada.
/// </summary>
public sealed class GeneradorDeEntregableTests
{
    private const string Titulo = "Respuesta del expediente 2026-000123";

    private static readonly EtiquetaDeFirmaVista Etiqueta = new(
        "Firmado electrónicamente por Ana Quispe, Director, Dirección", "Ana Quispe", "Director", "Dirección",
        new DateTimeOffset(2026, 9, 2, 15, 0, 0, TimeSpan.Zero), "02/09/2026 10:00 a. m.", ResultadoDeFirma.Aprobado,
        new string('a', 64), "ABCD1234EFGH", EtiquetasDeFirma.Leyenda);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Un PDF de prueba de <paramref name="paginas"/> páginas, hecho con QuestPDF.</summary>
    private static byte[] Original(int paginas)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        return Document.Create(documento =>
        {
            for (var i = 1; i <= paginas; i++)
            {
                var numero = i;
                documento.Page(pagina => pagina.Content().Text($"Certificado, página {numero}"));
            }
        }).GeneratePdf();
    }

    private static int Paginas(byte[] pdf)
    {
        using var flujo = new MemoryStream(pdf);
        using var documento = PdfReader.Open(flujo, PdfDocumentOpenMode.Import);
        return documento.PageCount;
    }

    [Fact]
    public async Task El_entregable_tiene_las_paginas_del_original_mas_la_hoja_de_firma()
    {
        var original = Original(2);

        var entregable = await new GeneradorDeEntregable().GenerarAsync(original, Etiqueta, Titulo, Ct);

        Assert.Equal(3, Paginas(entregable));
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(entregable, 0, 5), StringComparison.Ordinal);
    }

    [Fact]
    public async Task El_original_no_cambia_y_el_entregable_es_otro_contenido()
    {
        var original = Original(1);
        var copia = (byte[])original.Clone();

        var entregable = await new GeneradorDeEntregable().GenerarAsync(original, Etiqueta, Titulo, Ct);

        Assert.Equal(copia, original);
        Assert.NotEqual(original, entregable);
        Assert.Equal(1, Paginas(original));
    }

    [Fact]
    public async Task El_entregable_lleva_titulo_e_idioma_es_PE()
    {
        var entregable = await new GeneradorDeEntregable().GenerarAsync(Original(1), Etiqueta, Titulo, Ct);

        using var flujo = new MemoryStream(entregable);
        using var documento = PdfReader.Open(flujo, PdfDocumentOpenMode.Import);
        Assert.Equal(Titulo, documento.Info.Title);
        Assert.Equal("es-PE", documento.Internals.Catalog.Elements.GetString("/Lang"));
    }

    [Fact]
    public async Task Un_pdf_que_no_se_puede_abrir_no_produce_entregable_y_avisa_que_no_esta_disponible()
    {
        var corrupto = Encoding.ASCII.GetBytes("esto no es un PDF");

        await Assert.ThrowsAsync<AlmacenamientoNoDisponibleException>(
            () => new GeneradorDeEntregable().GenerarAsync(corrupto, Etiqueta, Titulo, Ct));
    }
}
