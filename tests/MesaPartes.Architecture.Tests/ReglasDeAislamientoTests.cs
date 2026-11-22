using System.Reflection;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Seguridad;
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
    /// <summary>Terminaciones de nombre de propiedad que identifican a la institución dueña de una fila.</summary>
    private static readonly string[] TerminacionesDePropiedadDeInstitucion = ["InstitucionId", "InstitucionPropietariaId"];

    /// <summary>
    /// Entidades de plataforma autorizadas a tener una propiedad de institución sin implementar
    /// <c>IPerteneceAInstitucion</c> (sin filtro global; con política y rol propios, P021). Agregar una entidad
    /// aquí es una decisión de la persona responsable y debe quedar en la especificación.
    /// </summary>
    private static readonly string[] EntidadesDePlataformaAutorizadas = ["ClaveInstitucion"];

    /// <summary>Archivos de producción autorizados a usar IgnoreQueryFilters (ruta relativa a src/).</summary>
    private static readonly string[] ArchivosAutorizadosParaIgnorarFiltros = [];

    [Fact]
    public void Toda_entidad_con_propiedad_de_institucion_implementa_IPerteneceAInstitucion_salvo_las_de_plataforma_autorizadas()
    {
        var dominio = CapasDeLaSolucion.Cargar(CapasDeLaSolucion.Domain);

        var incumplen = EntidadesQueIncumplen(dominio.GetTypes());

        Assert.True(incumplen.Count == 0,
            $"Entidades con propiedad terminada en {string.Join(" o ", TerminacionesDePropiedadDeInstitucion)} " +
            $"sin {NombreDeLaInterfaz} y fuera de la lista de plataforma: {string.Join(", ", incumplen)}");
    }

    [Fact]
    public void La_lista_de_plataforma_autorizada_contiene_solo_ClaveInstitucion()
    {
        Assert.Equal(["ClaveInstitucion"], EntidadesDePlataformaAutorizadas);
    }

    [Fact]
    public void Las_entidades_de_plataforma_autorizadas_existen_en_Domain_y_no_implementan_la_interfaz()
    {
        var dominio = CapasDeLaSolucion.Cargar(CapasDeLaSolucion.Domain);

        foreach (var nombre in EntidadesDePlataformaAutorizadas)
        {
            var tipo = dominio.GetTypes().SingleOrDefault(t => t.Name == nombre);
            Assert.NotNull(tipo);
            Assert.DoesNotContain(tipo.GetInterfaces(), i => i.Name == NombreDeLaInterfaz);
        }
    }

    [Fact]
    public void La_regla_detecta_una_entidad_con_InstitucionPropietariaId_que_no_es_de_plataforma()
    {
        var incumplen = EntidadesQueIncumplen([typeof(EntidadAjenaConPropietaria), typeof(ClaveInstitucion)]);

        var unica = Assert.Single(incumplen);
        Assert.EndsWith(nameof(EntidadAjenaConPropietaria), unica);
    }

    [Fact]
    public void La_regla_detecta_una_entidad_con_InstitucionId_sin_la_interfaz()
    {
        var incumplen = EntidadesQueIncumplen([typeof(EntidadAjenaConInstitucion)]);

        Assert.Single(incumplen);
    }

    /// <summary>Entidades (clases concretas) con una propiedad de institución que no cumplen la regla.</summary>
    private static List<string?> EntidadesQueIncumplen(IEnumerable<Type> tipos) =>
        tipos
            .Where(t => t.IsClass && !t.IsAbstract)
            .Where(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Any(p => TerminacionesDePropiedadDeInstitucion.Any(f => p.Name.EndsWith(f, StringComparison.Ordinal))))
            .Where(t => !EntidadesDePlataformaAutorizadas.Contains(t.Name))
            .Where(t => t.GetInterfaces().All(i => i.Name != NombreDeLaInterfaz))
            .Select(t => t.FullName)
            .ToList();

    private sealed class EntidadAjenaConPropietaria
    {
        public Guid InstitucionPropietariaId { get; set; }
    }

    private sealed class EntidadAjenaConInstitucion
    {
        public Guid InstitucionId { get; set; }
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
