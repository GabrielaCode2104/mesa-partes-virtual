using System.Reflection;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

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
        var entidades = dominio.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.GetInterfaces().Any(i => i.Name == NombreDeLaInterfaz))
            .ToList();

        if (entidades.Count == 0)
        {
            return; // Regla vacía hasta que existan entidades por institución en el dominio.
        }

        // T030: se construye el DbContext real (sin abrir ninguna conexión) y se recorre su modelo de EF Core;
        // CADA entidad por institución debe estar mapeada y tener su propio filtro global de consultas.
        var opciones = new DbContextOptionsBuilder<MesaPartesDbContext>().UseNpgsql("Host=localhost").Options;
        using var contexto = new MesaPartesDbContext(opciones, new ContextoFalso(), new RelojFalso());

        var sinFiltro = entidades
            .Where(t => (contexto.Model.FindEntityType(t)?.GetDeclaredQueryFilters().Count ?? 0) == 0)
            .Select(t => t.FullName)
            .ToList();

        Assert.True(sinFiltro.Count == 0,
            $"Entidades por institución sin filtro global en el modelo de EF Core: {string.Join(", ", sinFiltro)}");
    }

    private sealed class ContextoFalso : IContextoDeInstitucion
    {
        public bool EstaFijado => false;

        public bool EsPlataforma => false;

        public Guid InstitucionId => throw new InvalidOperationException("Sin institución.");
    }

    private sealed class RelojFalso : IReloj
    {
        public DateTimeOffset AhoraUtc => DateTimeOffset.UnixEpoch;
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
