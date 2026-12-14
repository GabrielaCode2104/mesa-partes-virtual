using System.Text.RegularExpressions;
using MesaPartes.Application.Compartido;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Instituciones;

namespace MesaPartes.Architecture.Tests;

/// <summary>
/// T476 (FR-002, FR-006, R-232): la web repite algunas reglas del servidor para validar y explicar antes de llamar a la API. Esas
/// copias viven en dos archivos (<c>web/src/areas/plataforma/instituciones/nombresReservados.ts</c> y
/// <c>web/src/reglasDelServidor.ts</c>) y los textos se arman con ellas. Estas pruebas leen esos archivos y exigen los mismos
/// valores que el servidor, y que ningún texto de la web vuelva a escribir a mano una de esas cifras.
/// </summary>
public sealed partial class ReglasCopiadasEnLaWebTests
{
    private static string RutaDeLaWeb(params string[] partes)
        => Path.Combine([CapasDeLaSolucion.RaizDelRepositorio(), "web", "src", .. partes]);

    [GeneratedRegex(@"NOMBRES_RESERVADOS\s*=\s*\[(?<lista>[^\]]*)\]")]
    private static partial Regex ListaDeNombresReservados();

    [GeneratedRegex(@"'(?<nombre>[^']*)'")]
    private static partial Regex TextoEntreComillas();

    [GeneratedRegex(@"export\s+const\s+(?<nombre>[A-Z_]+)\s*=\s*(?<valor>[0-9_]+)\s*$", RegexOptions.Multiline)]
    private static partial Regex CifraExportada();

    /// <summary>Una cifra de las reglas escrita a mano dentro de un texto.</summary>
    [GeneratedRegex(@"No se puede usar www|\b(12|128) caracteres|\b12 y 128\b|en 10 minutos|\b(1|5|20) MB\b|\b10 archivos\b|1024 × 1024|de 3 a 30 caracteres")]
    private static partial Regex CifraEscritaAMano();

    [Fact]
    public void Los_nombres_reservados_de_la_web_son_los_del_servidor_en_el_mismo_orden()
    {
        var archivo = File.ReadAllText(RutaDeLaWeb("areas", "plataforma", "instituciones", "nombresReservados.ts"));

        var lista = ListaDeNombresReservados().Match(archivo);
        Assert.True(lista.Success, "nombresReservados.ts debe exportar NOMBRES_RESERVADOS como una lista.");
        var nombres = TextoEntreComillas().Matches(lista.Groups["lista"].Value).Select(m => m.Groups["nombre"].Value).ToArray();

        Assert.Equal(Subdominio.NombresReservados.Order(StringComparer.Ordinal), nombres.Order(StringComparer.Ordinal));
        Assert.Equal(nombres.Length, nombres.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Las_cifras_de_la_web_son_las_del_servidor()
    {
        var seguridad = new SeguridadOptions();
        var esperadas = new Dictionary<string, long>
        {
            ["SUBDOMINIO_LONGITUD_MINIMA"] = Subdominio.LongitudMinima,
            ["SUBDOMINIO_LONGITUD_MAXIMA"] = Subdominio.LongitudMaxima,
            ["CONTRASENA_LONGITUD_MINIMA"] = seguridad.LongitudMinimaDeContrasena,
            ["CONTRASENA_LONGITUD_MAXIMA"] = seguridad.LongitudMaximaDeContrasena,
            ["MINUTOS_DE_VIGENCIA_DEL_CODIGO"] = (long)seguridad.VigenciaDelCodigo.TotalMinutes,
            ["LOGOTIPO_BYTES_MAXIMOS"] = Logotipo.TamanoMaximo,
            ["LOGOTIPO_LADO_MAXIMO"] = Logotipo.DimensionMaxima,
            ["ADJUNTO_BYTES_MAXIMOS"] = ReglasDeDocumentos.TamanoMaximoPorArchivo,
            ["ADJUNTOS_MAXIMOS_POR_EXPEDIENTE"] = ReglasDeDocumentos.ArchivosMaximosPorExpediente,
            ["ADJUNTOS_BYTES_MAXIMOS_POR_EXPEDIENTE"] = ReglasDeDocumentos.TamanoMaximoPorExpediente,
        };

        var archivo = File.ReadAllText(RutaDeLaWeb("reglasDelServidor.ts"));
        var leidas = CifraExportada().Matches(archivo).ToDictionary(
            m => m.Groups["nombre"].Value,
            m => long.Parse(m.Groups["valor"].Value.Replace("_", string.Empty, StringComparison.Ordinal), System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(esperadas.OrderBy(par => par.Key, StringComparer.Ordinal), leidas.OrderBy(par => par.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void Ningun_texto_de_la_web_escribe_a_mano_una_cifra_de_las_reglas()
    {
        var origen = RutaDeLaWeb();
        var copias = Directory.EnumerateFiles(origen, "*.ts*", SearchOption.AllDirectories)
            .Where(ruta => (ruta.EndsWith(".ts", StringComparison.Ordinal) || ruta.EndsWith(".tsx", StringComparison.Ordinal))
                && !ruta.Contains(".test.", StringComparison.Ordinal)
                && !ruta.EndsWith(".d.ts", StringComparison.Ordinal))
            .SelectMany(ruta => File.ReadLines(ruta).Select((linea, indice) => (ruta, linea, numero: indice + 1)))
            .Where(fila => !EsComentario(fila.linea) && CifraEscritaAMano().IsMatch(fila.linea))
            .Select(fila => $"{Path.GetRelativePath(origen, fila.ruta)}:{fila.numero} {fila.linea.Trim()}")
            .ToList();

        Assert.True(copias.Count == 0, "Textos con una cifra de las reglas escrita a mano:\n" + string.Join('\n', copias));
    }

    private static bool EsComentario(string linea)
    {
        var recortada = linea.TrimStart();
        return recortada.StartsWith("//", StringComparison.Ordinal)
            || recortada.StartsWith("/*", StringComparison.Ordinal)
            || recortada.StartsWith('*');
    }
}
