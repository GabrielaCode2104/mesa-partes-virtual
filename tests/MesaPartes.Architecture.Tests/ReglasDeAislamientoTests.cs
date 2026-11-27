using System.Reflection;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Cifrado;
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
    private static readonly string[] EntidadesDePlataformaAutorizadas = ["ClaveInstitucion", "InvitacionPlataforma"];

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
    public void La_lista_de_plataforma_autorizada_contiene_solo_ClaveInstitucion_e_InvitacionPlataforma()
    {
        Assert.Equal(["ClaveInstitucion", "InvitacionPlataforma"], EntidadesDePlataformaAutorizadas);
    }

    [Fact]
    public void Toda_entidad_de_plataforma_sin_institucion_implementa_IDePlataforma_y_esta_en_la_lista()
    {
        var dominio = CapasDeLaSolucion.Cargar(CapasDeLaSolucion.Domain);

        var dePlataforma = dominio.GetTypes().Where(t => t.GetInterfaces().Any(i => i.Name == "IDePlataforma")).Select(t => t.Name).ToList();

        Assert.Equal(["InvitacionPlataforma"], dePlataforma);
        Assert.All(dePlataforma, nombre => Assert.Contains(nombre, EntidadesDePlataformaAutorizadas));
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

    // ---------- Recorrido del modelo de EF Core de cada DbContext (T030, P023) ----------

    private const string ColumnaDeInstitucion = "institucion_id";

    /// <summary>
    /// Tablas que no tienen <c>institucion_id</c> pero dependen de un usuario y por eso también deben tener filtro de
    /// consulta propio (<c>data-model.md</c> «tokens_usuario»).
    /// </summary>
    private static readonly string[] TablasDependientesDeUsuario = ["tokens_usuario"];

    private static readonly Dictionary<Type, Func<DbContext>> FabricasDeContextos = new()
    {
        [typeof(MesaPartesDbContext)] = () => new MesaPartesDbContext(
            new DbContextOptionsBuilder<MesaPartesDbContext>().UseNpgsql("Host=localhost").Options, new ContextoFalso(), new RelojFalso()),
        [typeof(ClavesDbContext)] = () => new ClavesDbContext(
            new DbContextOptionsBuilder<ClavesDbContext>().UseNpgsql("Host=localhost").Options),
    };

    [Fact]
    public void Todo_DbContext_de_Infrastructure_esta_cubierto_por_la_regla()
    {
        var contextos = typeof(MesaPartesDbContext).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(DbContext).IsAssignableFrom(t))
            .ToList();

        Assert.NotEmpty(contextos);
        var sinCubrir = contextos.Where(t => !FabricasDeContextos.ContainsKey(t)).Select(t => t.Name).ToList();
        Assert.True(sinCubrir.Count == 0,
            $"DbContext sin fábrica en esta prueba (agregarla o excluirlo con motivo): {string.Join(", ", sinCubrir)}");
    }

    [Fact]
    public void Toda_entidad_con_institucion_id_de_cualquier_DbContext_tiene_filtro_de_consulta_propio_salvo_las_de_plataforma_autorizadas()
    {
        foreach (var (tipo, fabrica) in FabricasDeContextos)
        {
            using var contexto = fabrica();

            var sinFiltro = EntidadesSinFiltro(contexto.Model);

            Assert.True(sinFiltro.Count == 0,
                $"{tipo.Name}: entidades con {ColumnaDeInstitucion} (o dependientes de usuario) sin filtro de consulta propio: " +
                string.Join(", ", sinFiltro));
        }
    }

    [Fact]
    public void La_regla_recorre_Sesion_MensajeSaliente_Usuario_y_tokens_usuario_y_todas_tienen_filtro()
    {
        using var contexto = FabricasDeContextos[typeof(MesaPartesDbContext)]();

        var evaluadas = EntidadesEvaluadas(contexto.Model).Select(t => t.ClrType.Name).ToList();

        foreach (var esperada in new[] { "Sesion", "MensajeSaliente", "Usuario", "IdentityUserToken<Guid>", "CodigoVerificacion", "Invitacion" })
        {
            Assert.Contains(esperada.Split('<')[0], evaluadas.Select(n => n.Split('`')[0]));
        }

        Assert.Empty(EntidadesSinFiltro(contexto.Model));
    }

    [Fact]
    public void La_regla_detecta_una_entidad_con_institucion_id_sin_filtro_de_consulta()
    {
        using var contexto = new ContextoDeDemostracion();

        var sinFiltro = EntidadesSinFiltro(contexto.Model);

        // Solo se marcan las que carecen de filtro: la entidad con filtro y la que no tiene institución quedan fuera.
        Assert.Equal(
            [nameof(ContextoDeDemostracion.EntidadSinFiltro), nameof(ContextoDeDemostracion.TokenSinFiltro)],
            sinFiltro.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void La_regla_detecta_una_tabla_dependiente_de_usuario_sin_filtro()
    {
        using var contexto = new ContextoDeDemostracion();

        // La tabla «tokens_usuario» de la demostración no tiene institucion_id pero sí debe tener filtro.
        Assert.Contains(nameof(ContextoDeDemostracion.TokenSinFiltro), EntidadesSinFiltro(contexto.Model));
    }

    [Fact]
    public void La_regla_no_marca_la_entidad_de_plataforma_autorizada()
    {
        using var contexto = FabricasDeContextos[typeof(ClavesDbContext)]();

        Assert.Contains(EntidadesEvaluadasSinExcepciones(contexto.Model), t => t.ClrType.Name == nameof(ClaveInstitucion));
        Assert.Empty(EntidadesSinFiltro(contexto.Model));
    }

    // ---------- Política de RLS de cada tabla con institución (T106, FR-033, RNF-13, principio II) ----------

    [Fact]
    public void Toda_tabla_con_institucion_id_o_dependiente_de_usuario_habilita_RLS_en_una_migracion()
    {
        using var contexto = FabricasDeContextos[typeof(MesaPartesDbContext)]();
        var tablas = EntidadesEvaluadas(contexto.Model).Select(t => t.GetTableName()!).Distinct().ToList();

        var sinRls = TablasSinRls(tablas, TextoDeLasMigraciones());

        Assert.True(tablas.Count >= 8, $"La regla evaluó solo {tablas.Count} tablas: no puede pasar de forma vacía.");
        Assert.True(sinRls.Count == 0,
            $"Tablas con institucion_id (o dependientes de usuario) sin HabilitarRls* en ninguna migración: {string.Join(", ", sinRls)}");
    }

    [Fact]
    public void La_regla_de_RLS_detecta_una_tabla_que_ninguna_migracion_protege()
    {
        const string migraciones = """
            migrationBuilder.HabilitarRls("casillas");
            migrationBuilder.HabilitarRlsInstitucionOpcional("usuarios");
            migrationBuilder.HabilitarRlsPorUsuario("tokens_usuario");
            // migrationBuilder.HabilitarRls("comentada");
            """;

        var sinRls = TablasSinRls(["casillas", "usuarios", "tokens_usuario", "tabla_nueva", "comentada"], migraciones);

        Assert.Equal(["comentada", "tabla_nueva"], sinRls.Order(StringComparer.Ordinal));
    }

    /// <summary>Tablas que ninguna llamada <c>HabilitarRls*("tabla")</c> de las migraciones protege (se ignoran los comentarios).</summary>
    private static List<string> TablasSinRls(IEnumerable<string> tablas, string textoDeMigraciones)
    {
        var sinComentarios = System.Text.RegularExpressions.Regex.Replace(textoDeMigraciones, @"//[^\r\n]*", string.Empty);
        var protegidas = System.Text.RegularExpressions.Regex.Matches(sinComentarios, @"HabilitarRls\w*\(\s*""([a-z_]+)""")
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
        return tablas.Where(t => !protegidas.Contains(t)).ToList();
    }

    private static string TextoDeLasMigraciones()
    {
        var carpeta = Path.Combine(
            CapasDeLaSolucion.RaizDelRepositorio(), "src", "MesaPartes.Infrastructure", "Persistencia", "Migraciones");
        var archivos = Directory.GetFiles(carpeta, "*.cs").Where(a => !a.EndsWith(".Designer.cs", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(archivos);
        return string.Join(Environment.NewLine, archivos.Select(File.ReadAllText));
    }

    private static List<string> EntidadesSinFiltro(Microsoft.EntityFrameworkCore.Metadata.IModel modelo)
        => EntidadesEvaluadas(modelo)
            .Where(t => t.GetDeclaredQueryFilters().Count == 0)
            .Select(t => t.ClrType.Name)
            .ToList();

    /// <summary>Entidades que deben tener filtro: las que no son de plataforma autorizada y tienen la columna de institución.</summary>
    private static IEnumerable<Microsoft.EntityFrameworkCore.Metadata.IEntityType> EntidadesEvaluadas(
        Microsoft.EntityFrameworkCore.Metadata.IModel modelo)
        => EntidadesEvaluadasSinExcepciones(modelo).Where(t => !EntidadesDePlataformaAutorizadas.Contains(t.ClrType.Name));

    private static IEnumerable<Microsoft.EntityFrameworkCore.Metadata.IEntityType> EntidadesEvaluadasSinExcepciones(
        Microsoft.EntityFrameworkCore.Metadata.IModel modelo)
        => modelo.GetEntityTypes()
            .Where(t => t.BaseType is null)
            .Where(t => t.GetProperties().Any(p => p.GetColumnName() == ColumnaDeInstitucion)
                        || TablasDependientesDeUsuario.Contains(t.GetTableName()));

    /// <summary>Contexto de demostración con una entidad sin filtro, una con filtro y un token sin filtro.</summary>
    private sealed class ContextoDeDemostracion : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
            => optionsBuilder.UseNpgsql("Host=localhost");

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<EntidadSinFiltro>().Property(e => e.InstitucionId).HasColumnName(ColumnaDeInstitucion);
            modelBuilder.Entity<EntidadConFiltro>().Property(e => e.InstitucionId).HasColumnName(ColumnaDeInstitucion);
            modelBuilder.Entity<EntidadConFiltro>().HasQueryFilter(e => e.InstitucionId != Guid.Empty);
            modelBuilder.Entity<TokenSinFiltro>().ToTable("tokens_usuario");

            // Una entidad sin la columna ni dependencia de usuario no se evalúa.
            modelBuilder.Entity<EntidadSinInstitucion>();
        }

        public sealed class EntidadSinFiltro
        {
            public Guid Id { get; set; }

            public Guid InstitucionId { get; set; }
        }

        public sealed class EntidadConFiltro
        {
            public Guid Id { get; set; }

            public Guid InstitucionId { get; set; }
        }

        public sealed class TokenSinFiltro
        {
            public Guid Id { get; set; }
        }

        public sealed class EntidadSinInstitucion
        {
            public Guid Id { get; set; }
        }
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
