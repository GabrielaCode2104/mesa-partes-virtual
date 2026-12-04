using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Aislamiento;

/// <summary>
/// T216 (RNF-18, SC-207): prueba estructural de aislamiento de ambos módulos. Descubre sola, en el modelo real de EF Core, toda
/// entidad con columna <c>institucion_id</c> y exige que implemente la interfaz de institución, tenga filtro global de consultas y
/// que su tabla, en la base real migrada, tenga RLS forzado con política. En cuanto exista una entidad del módulo 2 sin alguna de
/// las tres cosas, esta prueba falla y nombra qué le falta.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class AislamientoEstructuralTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private readonly string _nombreBase = "t216_" + Guid.NewGuid().ToString("N");

    public async ValueTask InitializeAsync()
        => await EsquemaInicial.PrepararAsync(postgres, _nombreBase, TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync() => await postgres.EliminarBaseAsync(_nombreBase);

    /// <summary>Entidades de plataforma con <c>institucion_id</c> y rol propio (las mismas que autoriza la regla de arquitectura del módulo 1).</summary>
    private static readonly string[] EntidadesDePlataformaAutorizadas = ["ClaveInstitucion", "InvitacionPlataforma"];

    /// <summary>Lo que se comprueba de una entidad por institución.</summary>
    public sealed record Entidad(string Nombre, bool ImplementaInterfaz, bool TieneFiltro, bool TieneRlsForzado);

    /// <summary>Regla pura: faltas de cada entidad (vacía si cumple las tres exigencias).</summary>
    public static IReadOnlyList<string> Faltas(IEnumerable<Entidad> entidades)
    {
        var faltas = new List<string>();
        foreach (var e in entidades)
        {
            if (!e.ImplementaInterfaz)
            {
                faltas.Add($"{e.Nombre}: no implementa IPerteneceAInstitucion");
            }

            if (!e.TieneFiltro)
            {
                faltas.Add($"{e.Nombre}: sin filtro global de consultas");
            }

            if (!e.TieneRlsForzado)
            {
                faltas.Add($"{e.Nombre}: su tabla no tiene RLS forzado con política de aislamiento");
            }
        }

        return faltas;
    }

    [Fact]
    public void La_regla_detecta_una_entidad_sin_interfaz_sin_filtro_o_sin_RLS()
    {
        var faltas = Faltas(
        [
            new Entidad("Completa", true, true, true),
            new Entidad("SinInterfaz", false, true, true),
            new Entidad("SinFiltro", true, false, true),
            new Entidad("SinRls", true, true, false),
            new Entidad("Nada", false, false, false),
        ]);

        Assert.Contains("SinInterfaz: no implementa IPerteneceAInstitucion", faltas);
        Assert.Contains("SinFiltro: sin filtro global de consultas", faltas);
        Assert.Contains(faltas, f => f.StartsWith("SinRls:", StringComparison.Ordinal));
        Assert.Equal(3, faltas.Count(f => f.StartsWith("Nada:", StringComparison.Ordinal)));
        Assert.DoesNotContain(faltas, f => f.StartsWith("Completa:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Toda_entidad_con_institucion_id_de_ambos_modulos_tiene_interfaz_filtro_global_y_RLS_forzado()
    {
        using var contexto = AbrirContexto();
        var tablasConRls = await TablasConRlsForzadoAsync();

        var entidades = contexto.Model.GetEntityTypes()
            .Where(t => t.GetProperties().Any(p => p.GetColumnName() == "institucion_id"))
            .Where(t => !EntidadesDePlataformaAutorizadas.Contains(t.ClrType.Name))
            .Select(t => new Entidad(
                t.ClrType.Name,
                typeof(IPerteneceAInstitucion).IsAssignableFrom(t.ClrType) || typeof(IConInstitucionOpcional).IsAssignableFrom(t.ClrType),
                t.GetDeclaredQueryFilters().Count > 0,
                tablasConRls.Contains(t.GetTableName() ?? string.Empty)))
            .ToList();

        Assert.NotEmpty(entidades); // la regla no puede pasar de forma vacía
        var faltas = Faltas(entidades);
        Assert.True(faltas.Count == 0, string.Join("; ", faltas));
    }

    [Fact]
    public async Task Toda_tabla_con_institucion_id_de_la_base_migrada_esta_representada_en_el_modelo_y_protegida()
    {
        // Recorre al revés: desde la base de datos. Una tabla con institucion_id sin entidad en el modelo (creada por SQL a mano)
        // también debe tener RLS forzado.
        await using var propietario = await AbrirAsync();
        var tablasConColumna = await LeerColumnaAsync(
            propietario,
            "SELECT table_name FROM information_schema.columns WHERE table_schema = 'public' AND column_name = 'institucion_id' " +
            // Las de plataforma (claves_institucion y auditoria_plataforma, esta con institucion_id opcional) llevan su propio rol y política.
            "AND is_nullable = 'NO' AND table_name NOT IN ('claves_institucion') ORDER BY table_name");
        var conRls = await TablasConRlsForzadoAsync();

        Assert.NotEmpty(tablasConColumna);
        Assert.Empty(tablasConColumna.Where(t => !conRls.Contains(t)).ToList());
    }

    // ---------- ayudantes ----------

    private MesaPartesDbContext AbrirContexto()
    {
        var opciones = new DbContextOptionsBuilder<MesaPartesDbContext>()
            .UseNpgsql(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Aplicacion))
            .Options;
        return new MesaPartesDbContext(opciones, new ContextoDeInstitucion(), new RelojSimulado());
    }

    private async Task<NpgsqlConnection> AbrirAsync()
    {
        var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Propietario));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        return conexion;
    }

    /// <summary>Tablas con RLS habilitado y forzado y una política cuya condición usa la variable de institución.</summary>
    private async Task<HashSet<string>> TablasConRlsForzadoAsync()
    {
        await using var propietario = await AbrirAsync();
        var tablas = await LeerColumnaAsync(
            propietario,
            "SELECT c.relname FROM pg_class c WHERE c.relkind = 'r' AND c.relrowsecurity AND c.relforcerowsecurity " +
            "AND EXISTS (SELECT 1 FROM pg_policies p WHERE p.tablename = c.relname AND p.qual LIKE '%app.institucion_id%' " +
            "AND p.with_check LIKE '%app.institucion_id%')");
        return [.. tablas];
    }

    private static async Task<List<string>> LeerColumnaAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        await using var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var valores = new List<string>();
        while (await lector.ReadAsync(TestContext.Current.CancellationToken))
        {
            valores.Add(lector.GetString(0));
        }

        return valores;
    }
}
