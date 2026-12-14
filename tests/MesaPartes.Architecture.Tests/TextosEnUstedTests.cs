using System.Text.RegularExpressions;

namespace MesaPartes.Architecture.Tests;

/// <summary>
/// T506, FR-319 y FR-251 (RNF-29): los textos que ve una persona tratan de usted y ninguno habla de «confirmar la recepción» de una
/// notificación, porque el administrado no confirma nada y dispone de cinco días hábiles para abrirla. Revisa los mensajes de la
/// API, las plantillas de correo y SMS y la página del simulador, con el mismo extractor de cadenas que
/// <see cref="TextosSinDosPuntosTests"/>. No se revisan los comentarios, las excepciones ni los registros de diagnóstico.
/// </summary>
public sealed partial class TextosEnUstedTests
{
    private static readonly string[] Capas =
    [
        CapasDeLaSolucion.Domain, CapasDeLaSolucion.Application, CapasDeLaSolucion.Infrastructure, CapasDeLaSolucion.Api,
    ];

    /// <summary>Código que no es un mensaje para una persona: excepciones, registros de diagnóstico y salida de consola.</summary>
    [GeneratedRegex(@"throw\s+new|LoggerMessage|WriteLine|Console\.|GeneratedRegex|UseNpgsql")]
    private static partial Regex SentenciaInterna();

    /// <summary>Formas de tuteo que no deben aparecer en un texto para una persona.</summary>
    [GeneratedRegex(@"\b(tu|tus|tuyo|tuya|puedes|tienes|debes|necesitas|quieres|sube|subes)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Tuteo();

    /// <summary>La frase que contradice a «no necesita confirmar nada» (FR-251): la recepción se abre, no se confirma.</summary>
    [GeneratedRegex(@"confirmar\s+(la\s+recepci[oó]n|que\s+la\s+recibi[oó])", RegexOptions.IgnoreCase)]
    private static partial Regex ConfirmarLaRecepcion();

    private static string RaizDelRepositorio => CapasDeLaSolucion.RaizDelRepositorio();

    [Theory]
    [InlineData("Puedes subir tu archivo", true)]
    [InlineData("Tienes cinco días", true)]
    [InlineData("Sube el documento", true)]
    [InlineData("Puede subir su archivo", false)]
    [InlineData("Tiene cinco días hábiles", false)]
    public void El_detector_reconoce_el_tuteo_y_deja_pasar_el_usted(string texto, bool tutea)
    {
        Assert.Equal(tutea, Tuteo().IsMatch(texto));
    }

    [Fact]
    public void El_barrido_alcanza_los_archivos_de_mensajes_plantillas_y_simulador()
    {
        var revisados = TextosRevisados().Select(t => t.Archivo).Distinct().ToList();

        Assert.Contains(revisados, a => a.EndsWith("PlantillasDeMensajes.cs", StringComparison.Ordinal));
        Assert.Contains(revisados, a => a.EndsWith("SimuladorDeMercadoPago.cs", StringComparison.Ordinal));
        Assert.Contains(revisados, a => a.EndsWith("ServicioDeGestion.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void Ningun_texto_de_la_API_ni_de_las_plantillas_tutea()
    {
        var infractores = TextosRevisados()
            .Where(t => Tuteo().IsMatch(t.Texto))
            .Select(t => $"{Path.GetRelativePath(RaizDelRepositorio, t.Archivo)} → {t.Texto.Trim()}")
            .ToList();

        Assert.True(infractores.Count == 0, "Reescriba en usted:\n" + string.Join("\n", infractores));
    }

    [Fact]
    public void Ningun_texto_dice_confirmar_la_recepcion()
    {
        var infractores = TextosRevisados()
            .Where(t => ConfirmarLaRecepcion().IsMatch(t.Texto))
            .Select(t => $"{Path.GetRelativePath(RaizDelRepositorio, t.Archivo)} → {t.Texto.Trim()}")
            .ToList();

        Assert.True(infractores.Count == 0, "El administrado no confirma nada, solo abre la notificación:\n" + string.Join("\n", infractores));
    }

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
