using System.Security.Cryptography;
using System.Text;
using MesaPartes.Application.Gestion;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Firmas;
using MesaPartes.Infrastructure.Documentos;
using PdfSharp.Pdf.IO;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MesaPartes.Application.Tests.Documentos;

/// <summary>
/// T496 y T516 (FR-316, FR-326, FR-327, R-234, R-235): el adaptador del entregable estampa el sello de firma sobre la última página
/// del original, en el margen inferior. Si el sello no cabe sin tapar contenido, agrega una página final solo con el sello. El
/// original no se modifica y el resultado lleva título e idioma <c>es-PE</c>. Un PDF que no se puede abrir no produce nada.
/// </summary>
public sealed class GeneradorDeEntregableTests
{
    private const string Titulo = "Respuesta del expediente 2026-000123";
    private const string Institucion = "I.E. Ñandú Señora de la Asunción";

    private static readonly EtiquetaDeFirmaVista Etiqueta = new(
        "Firmado electrónicamente por Ana Quispe, Director, Dirección", "Ana Quispe", "Director", "Dirección",
        new DateTimeOffset(2026, 9, 2, 15, 0, 0, TimeSpan.Zero), "02/09/2026 10:00 a. m.", ResultadoDeFirma.Aprobado,
        string.Concat(Enumerable.Repeat("0123456789abcdef", 4)), "ABCD1234EFGH", EtiquetasDeFirma.Leyenda);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Un PDF de prueba de <paramref name="paginas"/> páginas con el texto arriba y el resto de la página libre.</summary>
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

    /// <summary>Un PDF cuya última página llega hasta el borde inferior, sin margen libre para el sello.</summary>
    private static byte[] OriginalConLaUltimaPaginaLlena(int paginas)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        return Document.Create(documento =>
        {
            for (var i = 1; i <= paginas; i++)
            {
                var numero = i;
                documento.Page(pagina =>
                {
                    pagina.Size(PageSizes.A4);
                    pagina.Content().Column(columna =>
                    {
                        columna.Item().Text($"Certificado, página {numero}");
                        columna.Item().ExtendVertical().AlignBottom().Text("Pie del certificado pegado al borde inferior");
                    });
                });
            }
        }).GeneratePdf();
    }

    private static int Paginas(byte[] pdf)
    {
        using var flujo = new MemoryStream(pdf);
        using var documento = PdfReader.Open(flujo, PdfDocumentOpenMode.Import);
        return documento.PageCount;
    }

    /// <summary>Cuántos flujos de contenido tiene la página: estampar agrega uno a la página que recibe el sello.</summary>
    private static int FlujosDeContenido(byte[] pdf, int pagina)
    {
        using var flujo = new MemoryStream(pdf);
        using var documento = PdfReader.Open(flujo, PdfDocumentOpenMode.Import);
        return documento.Pages[pagina].Contents.Elements.Count;
    }

    private static string Huella(byte[] contenido) => Convert.ToHexString(SHA256.HashData(contenido));

    private static Task<byte[]> GenerarAsync(byte[] original)
        => new GeneradorDeEntregable().GenerarAsync(original, Etiqueta, Titulo, Institucion, Ct);

    [Fact]
    public async Task Si_el_sello_cabe_el_entregable_tiene_las_mismas_paginas_que_el_original()
    {
        var original = Original(2);

        var entregable = await GenerarAsync(original);

        Assert.Equal(2, Paginas(entregable));
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(entregable, 0, 5), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Si_el_sello_no_cabe_sin_tapar_contenido_agrega_una_pagina_final_solo_con_el_sello()
    {
        var original = OriginalConLaUltimaPaginaLlena(2);

        var entregable = await GenerarAsync(original);

        Assert.Equal(3, Paginas(entregable));
    }

    [Fact]
    public async Task El_sello_se_estampa_solo_en_la_ultima_pagina_y_las_anteriores_quedan_como_estaban()
    {
        var original = Original(2);

        var entregable = await GenerarAsync(original);

        Assert.Equal(FlujosDeContenido(original, 0), FlujosDeContenido(entregable, 0));
        Assert.True(FlujosDeContenido(entregable, 1) > FlujosDeContenido(original, 1), "La última página no recibió el sello.");
    }

    [Fact]
    public async Task La_huella_del_original_no_cambia_y_el_original_queda_intacto()
    {
        var original = Original(1);
        var copia = (byte[])original.Clone();
        var huella = Huella(original);

        var entregable = await GenerarAsync(original);

        Assert.Equal(copia, original);
        Assert.Equal(huella, Huella(original));
        Assert.NotEqual(huella, Huella(entregable));
        Assert.Equal(1, Paginas(original));
    }

    [Fact]
    public async Task La_huella_del_original_tampoco_cambia_cuando_el_sello_va_en_una_pagina_final()
    {
        var original = OriginalConLaUltimaPaginaLlena(1);
        var huella = Huella(original);

        var entregable = await GenerarAsync(original);

        Assert.Equal(huella, Huella(original));
        Assert.Equal(1, Paginas(original));
        Assert.Equal(2, Paginas(entregable));
    }

    [Fact]
    public async Task El_entregable_lleva_titulo_e_idioma_es_PE()
    {
        var entregable = await GenerarAsync(Original(1));

        using var flujo = new MemoryStream(entregable);
        using var documento = PdfReader.Open(flujo, PdfDocumentOpenMode.Import);
        Assert.Equal(Titulo, documento.Info.Title);
        Assert.Equal("es-PE", documento.Internals.Catalog.Elements.GetString("/Lang"));
    }

    [Fact]
    public async Task Un_pdf_que_no_se_puede_abrir_no_produce_entregable_y_avisa_que_no_esta_disponible()
    {
        var corrupto = Encoding.ASCII.GetBytes("esto no es un PDF");

        await Assert.ThrowsAsync<AlmacenamientoNoDisponibleException>(() => GenerarAsync(corrupto));
    }

    [Fact]
    public void El_texto_del_sello_no_contiene_doble_punto_ni_termina_en_punto()
    {
        var textos = TextosDelSello.De(Etiqueta).Todos();

        Assert.NotEmpty(textos);
        foreach (var texto in textos)
        {
            Assert.DoesNotContain("..", texto, StringComparison.Ordinal);
            Assert.False(texto.EndsWith('.'), $"Termina en punto «{texto}»");
            Assert.DoesNotContain(": ", texto, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void El_texto_del_sello_lleva_firmante_cargo_area_fecha_resultado_codigo_huella_en_dos_lineas_y_leyenda()
    {
        var textos = TextosDelSello.De(Etiqueta);

        Assert.Equal("Firmado electrónicamente", textos.Titulo);
        Assert.Equal("Ana Quispe", textos.Firmante);
        Assert.Equal("Director, Dirección", textos.CargoYArea);
        Assert.Equal("02/09/2026 10:00 a. m. · Aprobado", textos.FechaYResultado);
        Assert.Equal("ABCD1234EFGH", textos.Codigo);
        Assert.Equal(32, textos.HuellaPrimeraLinea.Length);
        Assert.Equal(32, textos.HuellaSegundaLinea.Length);
        Assert.Equal(Etiqueta.Sha256, textos.HuellaPrimeraLinea + textos.HuellaSegundaLinea);
        Assert.Equal("Firma electrónica simple. No es firma digital con certificado acreditado", textos.Leyenda);
    }

    [Theory]
    [InlineData("MWMWMWMWMWMW", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
    [InlineData("WWWWWWWWWWWW", "ffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff")]
    [InlineData("0O1I2S5Z8B6G", "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee")]
    public async Task El_sello_se_genera_con_los_caracteres_mas_anchos_del_codigo_y_de_la_huella(string codigo, string huella)
    {
        var etiqueta = Etiqueta with { CodigoDeVerificacion = codigo, Sha256 = huella };

        var entregable = await new GeneradorDeEntregable().GenerarAsync(Original(1), etiqueta, Titulo, Institucion, Ct);

        Assert.Equal(1, Paginas(entregable));
    }

    [Fact]
    public async Task Generar_varios_entregables_a_la_vez_con_el_mismo_adaptador_no_falla()
    {
        // El adaptador es un singleton y la API notifica varios expedientes al mismo tiempo.
        var generador = new GeneradorDeEntregable();
        var originales = new[] { Original(1), OriginalConLaUltimaPaginaLlena(1), Original(2), OriginalConLaUltimaPaginaLlena(2) };

        var resultados = await Task.WhenAll(Enumerable.Range(0, 16).Select(i =>
            Task.Run(() => generador.GenerarAsync(originales[i % originales.Length], Etiqueta, Titulo, Institucion, Ct), Ct)));

        Assert.All(resultados, entregable => Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(entregable, 0, 5), StringComparison.Ordinal));
    }

    [Fact]
    public void El_medidor_ve_espacio_libre_en_una_pagina_con_poco_texto_y_ninguno_en_una_pagina_llena()
    {
        var conEspacio = EspacioLibreAbajo(Original(1));
        var lleno = EspacioLibreAbajo(OriginalConLaUltimaPaginaLlena(1));

        Assert.True(conEspacio > 600, $"Esperaba más de 600 pt libres y hubo {conEspacio}.");
        Assert.True(lleno < 20, $"Esperaba menos de 20 pt libres y hubo {lleno}.");
    }

    [Fact]
    public async Task El_sello_estampado_queda_dentro_de_la_pagina_en_el_margen_inferior_y_sobre_el_contenido_original()
    {
        var original = Original(1);

        var entregable = await GenerarAsync(original);

        // Lo más bajo que se dibuja en la página es el borde inferior del sello, a su margen inferior del borde de la página.
        var bajo = EspacioLibreAbajo(entregable);
        Assert.InRange(bajo, SelloDeFirma.MargenInferior - 1, SelloDeFirma.MargenInferior + 1);
    }

    private static double EspacioLibreAbajo(byte[] pdf)
    {
        using var flujo = new MemoryStream(pdf);
        using var documento = PdfReader.Open(flujo, PdfDocumentOpenMode.Import);
        return MedidorDeContenido.EspacioLibreAbajo(documento.Pages[documento.PageCount - 1]);
    }

    [Fact]
    public void Un_resultado_denegado_se_escribe_Denegado()
    {
        var denegada = Etiqueta with { Resultado = ResultadoDeFirma.Denegado };

        Assert.EndsWith("· Denegado", TextosDelSello.De(denegada).FechaYResultado, StringComparison.Ordinal);
    }
}
