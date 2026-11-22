using System.Reflection;

namespace MesaPartes.Architecture.Tests;

/// <summary>
/// Reglas de aislamiento multiinstitucional (principio II, FR-033). Mientras no existan entidades
/// con <c>InstitucionId</c> las reglas pasan de forma vacía; se activan solas cuando aparezcan.
/// </summary>
public class ReglasDeAislamientoTests
{
    private const string NombreDeLaInterfaz = "IPerteneceAInstitucion";
    private const string PropiedadDeInstitucion = "InstitucionId";

    /// <summary>Archivos de producción autorizados a usar IgnoreQueryFilters (ruta relativa a src/).</summary>
    private static readonly string[] ArchivosAutorizadosParaIgnorarFiltros = [];

    [Fact]
    public void Toda_entidad_con_InstitucionId_implementa_IPerteneceAInstitucion()
    {
        var dominio = CapasDeLaSolucion.Cargar(CapasDeLaSolucion.Domain);

        var entidades = dominio.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract)
            .Where(t => t.GetProperty(PropiedadDeInstitucion, BindingFlags.Public | BindingFlags.Instance) is not null)
            .ToList();

        var incumplen = entidades
            .Where(t => t.GetInterfaces().All(i => i.Name != NombreDeLaInterfaz))
            .Select(t => t.FullName)
            .ToList();

        Assert.True(incumplen.Count == 0,
            $"Entidades con {PropiedadDeInstitucion} sin {NombreDeLaInterfaz}: {string.Join(", ", incumplen)}");
    }

    [Fact]
    public void Toda_entidad_que_implementa_IPerteneceAInstitucion_tiene_filtro_global_en_Infrastructure()
    {
        var dominio = CapasDeLaSolucion.Cargar(CapasDeLaSolucion.Domain);
        var hayEntidades = dominio.GetTypes()
            .Any(t => t.IsClass && !t.IsAbstract && t.GetInterfaces().Any(i => i.Name == NombreDeLaInterfaz));

        if (!hayEntidades)
        {
            return; // Regla vacía hasta que existan entidades (T028 y siguientes).
        }

        // TODO (T030, que crea el DbContext base con los filtros globales por institucion_id):
        // reemplazar esta comprobación de texto por una que construya el DbContext y recorra el modelo
        // de EF Core (Model.GetEntityTypes()), verificando que CADA entidad que implementa
        // IPerteneceAInstitucion tenga su propio filtro de consulta (GetQueryFilter() distinto de null).
        // Buscar el texto "HasQueryFilter" solo prueba que aparece en algún archivo, no que cada entidad
        // quede filtrada. El comportamiento real también lo cubren las pruebas de integración de T029.
        var hayFiltro = CapasDeLaSolucion.ArchivosDeCodigoFuente(CapasDeLaSolucion.Infrastructure)
            .Any(a => File.ReadAllText(a).Contains("HasQueryFilter", StringComparison.Ordinal));

        Assert.True(hayFiltro, "Existen entidades por institución pero Infrastructure no declara ningún HasQueryFilter.");
    }

    [Fact]
    public void IgnoreQueryFilters_solo_aparece_en_la_lista_autorizada()
    {
        var raizSrc = Path.Combine(CapasDeLaSolucion.RaizDelRepositorio(), "src");

        var usos = CapasDeLaSolucion.ArchivosDeCodigoFuente()
            .Where(a => File.ReadAllText(a).Contains("IgnoreQueryFilters", StringComparison.Ordinal))
            .Select(a => Path.GetRelativePath(raizSrc, a).Replace('\\', '/'))
            .Where(a => !ArchivosAutorizadosParaIgnorarFiltros.Contains(a))
            .ToList();

        Assert.True(usos.Count == 0,
            $"IgnoreQueryFilters fuera de la lista autorizada: {string.Join(", ", usos)}");
    }
}
