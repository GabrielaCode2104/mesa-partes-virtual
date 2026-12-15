using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MesaPartes.Infrastructure.Documentos;

/// <summary>
/// Dibuja el sello de firma del PDF entregable con QuestPDF (T516, FR-327, R-235): un recuadro de borde fino marrón con fondo crema
/// muy suave, una marca de verificación a la izquierda, «Firmado electrónicamente», el firmante en negrita, su cargo y área, la
/// fecha y hora con el resultado, el código de verificación y la huella del original en dos líneas, ambos en letra monoespaciada,
/// y la leyenda de firma electrónica simple al pie. Devuelve PDF de una página; PDFsharp lo estampa o lo agrega.
/// </summary>
public static class SelloDeFirma
{
    /// <summary>Margen lateral del sello respecto de la página, en puntos.</summary>
    public const float MargenLateral = 36;

    /// <summary>Distancia del sello al borde inferior de la página, en puntos.</summary>
    public const float MargenInferior = 24;

    /// <summary>Alto reservado para el sello, en puntos. El recuadro se dibuja al pie de esta franja y mide menos.</summary>
    public const float Alto = 150;

    /// <summary>Aire mínimo entre el contenido del original y el sello, en puntos.</summary>
    public const float Holgura = 10;

    // Colores de la aplicación (tokens.css): tinta suave para el borde, papel claro para el fondo y tinta sepia para el texto.
    private const string Marron = "#5C4630";
    private const string Crema = "#FBF6EC";
    private const string Tinta = "#3B2A1A";
    private const string Filete = "#C9B793";

    // Proporción del ancho de cada celda de la letra monoespaciada respecto del cuerpo de la letra.
    // Cada celda es más ancha que la letra más ancha de Lato que puede llevar: la «M» y la «W» en negrita del código de verificación
    // (alfabeto de Crockford) y los dígitos hexadecimales de la huella. Un carácter que excede su celda hace fallar el diseño.
    private const float AnchoDeCeldaDelCodigo = 1.15f;
    private const float AnchoDeCeldaDeLaHuella = 0.9f;

    private const string MarcaDeVerificacion =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\"><circle cx=\"12\" cy=\"12\" r=\"11\" fill=\"#5C4630\"/>" +
        "<path d=\"M6.5 12.5l3.8 3.8 7.2-8\" fill=\"none\" stroke=\"#FBF6EC\" stroke-width=\"2.4\" stroke-linecap=\"round\" stroke-linejoin=\"round\"/></svg>";

    /// <summary>El PDF de una página con solo el sello, de <paramref name="ancho"/> puntos de ancho y <see cref="Alto"/> de alto.</summary>
    public static byte[] SoloElSello(TextosDelSello textos, float ancho)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        return Document.Create(documento => documento.Page(pagina =>
        {
            pagina.Size(new PageSize(ancho, Alto));
            pagina.Margin(0);
            pagina.Content().AlignBottom().Element(contenedor => Recuadro(contenedor, textos));
        })).GeneratePdf();
    }

    /// <summary>
    /// La página final con solo el sello, del tamaño de la última del original, con el nombre de la institución como encabezado y el
    /// sello debajo.
    /// </summary>
    public static byte[] PaginaFinal(TextosDelSello textos, string nombreDeLaInstitucion, float ancho, float alto)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        return Document.Create(documento => documento.Page(pagina =>
        {
            pagina.Size(new PageSize(ancho, alto));
            pagina.Margin(MargenLateral);
            pagina.DefaultTextStyle(estilo => estilo.FontColor(Tinta));
            pagina.Header().PaddingBottom(14).Text(nombreDeLaInstitucion).FontSize(14).SemiBold();
            pagina.Content().Element(contenedor => Recuadro(contenedor, textos));
        })).GeneratePdf();
    }

    /// <summary>
    /// Letra monoespaciada sin depender de una fuente: QuestPDF solo trae Lato y no usa las fuentes del equipo, así que cada carácter
    /// va en una celda del mismo ancho. El resultado se lee como letra monoespaciada en cualquier servidor.
    /// </summary>
    private static void Monoespaciada(IContainer contenedor, string texto, float cuerpo, bool negrita)
    {
        var ancho = cuerpo * (negrita ? AnchoDeCeldaDelCodigo : AnchoDeCeldaDeLaHuella);
        contenedor.Row(fila =>
        {
            foreach (var caracter in texto)
            {
                var celda = fila.ConstantItem(ancho).AlignCenter().Text(caracter.ToString()).FontSize(cuerpo);
                if (negrita)
                {
                    celda.Bold();
                }
            }
        });
    }

    private static void Recuadro(IContainer contenedor, TextosDelSello textos)
    {
        contenedor
            .Border(0.75f).BorderColor(Marron).Background(Crema).Padding(9)
            .DefaultTextStyle(estilo => estilo.FontColor(Tinta))
            .Column(columna =>
            {
                columna.Item().Row(fila =>
                {
                    fila.Spacing(9);
                    fila.ConstantItem(24).Height(24).Svg(MarcaDeVerificacion);
                    fila.RelativeItem().Column(datos =>
                    {
                        datos.Item().Text(textos.Titulo).FontSize(8.5f).SemiBold().FontColor(Marron);
                        datos.Item().Text(textos.Firmante).FontSize(11.5f).Bold();
                        datos.Item().Text(textos.CargoYArea).FontSize(8.5f);
                        datos.Item().Text(textos.FechaYResultado).FontSize(8.5f);
                        datos.Item().PaddingTop(3).Row(codigo =>
                        {
                            codigo.AutoItem().PaddingRight(4).Text(TextosDelSello.RotuloDelCodigo).FontSize(8);
                            codigo.AutoItem().Element(c => Monoespaciada(c, textos.Codigo, 9, negrita: true));
                        });
                        datos.Item().PaddingTop(2).Text(TextosDelSello.RotuloDeLaHuella).FontSize(7.5f);
                        datos.Item().Element(c => Monoespaciada(c, textos.HuellaPrimeraLinea, 7, negrita: false));
                        datos.Item().Element(c => Monoespaciada(c, textos.HuellaSegundaLinea, 7, negrita: false));
                    });
                });
                columna.Item().PaddingTop(6).BorderTop(0.5f).BorderColor(Filete).PaddingTop(3).Text(textos.Leyenda).FontSize(7.5f).Italic();
            });
    }
}
