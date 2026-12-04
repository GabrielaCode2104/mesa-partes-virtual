using System.Text.RegularExpressions;

namespace MesaPartes.Architecture.Tests;

/// <summary>
/// T372, RNF-29 a (observación 10): ningún texto que ve una persona usa dos puntos ni punto y coma dentro de una oración. Revisa los
/// mensajes de la API (errores de dominio y de aplicación), las plantillas de correo y SMS y la página del simulador de pago.
/// Valen las horas (3:27), las direcciones que siguen a los dos puntos y los rótulos (el texto termina en «:»).
/// No se revisan los comentarios, las excepciones, los registros de diagnóstico ni la salida de los comandos de consola.
/// </summary>
public sealed partial class TextosSinDosPuntosTests
{
    private static readonly string[] Capas =
    [
        CapasDeLaSolucion.Domain, CapasDeLaSolucion.Application, CapasDeLaSolucion.Infrastructure, CapasDeLaSolucion.Api,
    ];

    /// <summary>Código que no es un mensaje para una persona: excepciones, registros de diagnóstico y salida de consola.</summary>
    [GeneratedRegex(@"throw\s+new|LoggerMessage|WriteLine|Console\.|GeneratedRegex|UseNpgsql")]
    private static partial Regex SentenciaInterna();

    /// <summary>Dos puntos seguidos de más texto o punto y coma seguido de más texto (no cuenta el «;» final de un texto).</summary>
    [GeneratedRegex(@";\s+\S|:\s+\S")]
    private static partial Regex Puntuacion();

    /// <summary>Dos puntos que preceden a una dirección (enlace) que se inserta en el texto.</summary>
    [GeneratedRegex(@":\s+\{\}\s*$")]
    private static partial Regex DireccionAlFinal();

    /// <summary>Tipo de contenido de una respuesta HTTP (<c>text/html; charset=utf-8</c>), que no es un texto para una persona.</summary>
    [GeneratedRegex(@"^[\w.+-]+/[\w.+-]+;\s*charset=[\w-]+$")]
    private static partial Regex TipoDeContenido();

    /// <summary>Texto que se envía al SMS como firma del remitente, que es un rótulo.</summary>
    private const string RotuloDelSms = "Mesa de Partes Virtual: ";

    private static string RaizDelRepositorio => CapasDeLaSolucion.RaizDelRepositorio();

    [Theory]
    [InlineData("var a = \"Revise esto: falta un dato\";", "Revise esto: falta un dato")]
    [InlineData("var a = \"Primero esto; luego aquello\";", "Primero esto; luego aquello")]
    [InlineData("var a = $\"Estado: {x}.\";", "Estado: {}.")]
    [InlineData("var a = $\"Hola {d[\"enlace\"]} y {y}: listo\";", "Hola {} y {}: listo")]
    [InlineData("var a = \"\"\"\n<p>Uno: dos</p>\n\"\"\";", "\n<p>Uno: dos</p>\n")]
    public void El_extractor_obtiene_las_cadenas_con_sus_expresiones_reemplazadas(string codigo, string esperado)
    {
        var textos = ExtractorDeTextosDeCsharp.Extraer(codigo);

        Assert.Equal(esperado, Assert.Single(textos).Texto);
    }

    [Theory]
    [InlineData("// Comentario: con dos puntos")]
    [InlineData("/* Otro: comentario */")]
    [InlineData("var c = ':';")]
    public void El_extractor_ignora_los_comentarios_y_los_caracteres(string codigo)
    {
        Assert.Empty(ExtractorDeTextosDeCsharp.Extraer(codigo));
    }

    [Fact]
    public void El_extractor_entrega_el_prefijo_de_la_sentencia_de_cada_cadena()
    {
        var textos = ExtractorDeTextosDeCsharp.Extraer("var a = 1; throw new Excepcion(\"Falta: algo\"); var b = \"Dato\";");

        Assert.Equal(2, textos.Count);
        Assert.Contains("throw new", textos[0].PrefijoDeLaSentencia);
        Assert.DoesNotContain("throw new", textos[1].PrefijoDeLaSentencia);
    }

    [Fact]
    public void El_barrido_alcanza_los_archivos_de_mensajes_plantillas_y_simulador()
    {
        var revisados = TextosRevisados().Select(t => t.Archivo).Distinct().ToList();

        Assert.Contains(revisados, a => a.EndsWith("PlantillasDeMensajes.cs", StringComparison.Ordinal));
        Assert.Contains(revisados, a => a.EndsWith("SimuladorDeMercadoPago.cs", StringComparison.Ordinal));
        Assert.Contains(revisados, a => a.EndsWith("Beneficiario.cs", StringComparison.Ordinal));
        Assert.Contains(revisados, a => a.EndsWith("ContratosDeTramites.cs", StringComparison.Ordinal));
        Assert.DoesNotContain(revisados, a => a.Contains("Migraciones", StringComparison.Ordinal));
    }

    [Fact]
    public void Ningun_texto_de_la_API_ni_de_las_plantillas_usa_dos_puntos_ni_punto_y_coma_dentro_de_una_oracion()
    {
        var infractores = TextosRevisados()
            .Where(t => EsInfractor(t.Texto))
            .Select(t => $"{Path.GetRelativePath(RaizDelRepositorio, t.Archivo)} → {t.Texto.Trim()}")
            .ToList();

        Assert.True(infractores.Count == 0, "Reescriba como dos oraciones:\n" + string.Join("\n", infractores));
    }

    private static bool EsInfractor(string texto)
    {
        if (TipoDeContenido().IsMatch(texto))
        {
            return false;
        }

        var sinRotulo = texto.StartsWith(RotuloDelSms, StringComparison.Ordinal) ? texto[RotuloDelSms.Length..] : texto;
        // Cada elemento HTML es un texto aparte, así «Elija el resultado:» antes de una lista es un rótulo.
        return HtmlEtiqueta().Split(sinRotulo)
            .Select(segmento => segmento.Trim())
            // Los dos puntos que preceden a una dirección insertada al final del texto (un enlace) valen.
            .Select(segmento => DireccionAlFinal().Replace(segmento, string.Empty))
            .Any(segmento => Puntuacion().IsMatch(segmento));
    }

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex HtmlEtiqueta();

    private static IEnumerable<(string Archivo, string Texto)> TextosRevisados()
    {
        foreach (var capa in Capas)
        {
            foreach (var archivo in CapasDeLaSolucion.ArchivosDeCodigoFuente(capa).Where(EsDeProduccion))
            {
                var esDelSimulador = archivo.Replace('\\', '/').Contains("/Pagos/Simulacion/", StringComparison.Ordinal);
                foreach (var texto in ExtractorDeTextosDeCsharp.Extraer(File.ReadAllText(archivo)))
                {
                    if (SentenciaInterna().IsMatch(texto.PrefijoDeLaSentencia))
                    {
                        continue;
                    }

                    // Las cadenas crudas son SQL, salvo la página HTML del simulador de pago.
                    if (texto.EsCruda && !esDelSimulador)
                    {
                        continue;
                    }

                    yield return (archivo, texto.Texto);
                }
            }
        }
    }

    private static bool EsDeProduccion(string archivo) =>
        !archivo.Replace('\\', '/').Contains("/Migraciones/", StringComparison.Ordinal);
}
