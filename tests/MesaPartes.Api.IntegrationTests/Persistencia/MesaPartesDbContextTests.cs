using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Domain.Compartido;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

/// <summary>
/// T030 con PostgreSQL real: nombres en snake_case, claves UUID v7 con la hora del reloj y filtro global por
/// institución que falla cerrado. Usa un contexto derivado con entidades de prueba.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class MesaPartesDbContextTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private readonly string _nombreBase = "t030_" + Guid.NewGuid().ToString("N");
    private readonly RelojSimulado _reloj = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, 500, TimeSpan.Zero));
    private string _cadena = null!;

    public async ValueTask InitializeAsync()
    {
        var resultado = await postgres.EjecutarScriptAsync(
            $"CREATE DATABASE {_nombreBase};", TestContext.Current.CancellationToken);
        Assert.Equal(0, resultado.ExitCode);

        _cadena = new NpgsqlConnectionStringBuilder(postgres.CadenaDeConexion) { Database = _nombreBase }.ConnectionString;

        using var contexto = Abrir(ContextoDe(Guid.NewGuid()));
        await contexto.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Las_tablas_y_columnas_se_crean_en_snake_case()
    {
        Assert.Equal(1, await ContarAsync(
            "SELECT count(*) FROM information_schema.tables WHERE table_name = 'documentos' AND table_schema = 'public'"));
        Assert.Equal(3, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'documentos' " +
            "AND column_name IN ('id', 'institucion_id', 'creado_en')"));
        Assert.Equal(1, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'parametros' AND column_name = 'nombre_del_parametro'"));
        Assert.Equal(1, await ContarAsync(
            "SELECT count(*) FROM information_schema.table_constraints WHERE table_name = 'documentos' AND constraint_name = 'pk_documentos'"));
    }

    [Fact]
    public async Task La_clave_primaria_es_uuid_v7_generado_con_la_hora_del_reloj()
    {
        var institucion = Guid.NewGuid();
        using var contexto = Abrir(ContextoDe(institucion));
        var primero = new DocumentoDePrueba { InstitucionId = institucion, Titulo = "uno" };
        contexto.Documentos.Add(primero);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);

        _reloj.Avanzar(TimeSpan.FromMinutes(5));
        var segundo = new DocumentoDePrueba { InstitucionId = institucion, Titulo = "dos" };
        contexto.Documentos.Add(segundo);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.True(Identificadores.EsUuidV7(primero.Id));
        Assert.True(Identificadores.EsUuidV7(segundo.Id));
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 12, 0, 0, 500, TimeSpan.Zero), Identificadores.InstanteDe(primero.Id));
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 12, 5, 0, 500, TimeSpan.Zero), Identificadores.InstanteDe(segundo.Id));
    }

    [Fact]
    public async Task Cada_contexto_solo_lee_las_filas_de_su_institucion()
    {
        var institucionA = Guid.NewGuid();
        var institucionB = Guid.NewGuid();
        using (var escritura = Abrir(ContextoDe(institucionA)))
        {
            escritura.Documentos.Add(new DocumentoDePrueba { InstitucionId = institucionA, Titulo = "de A 1" });
            escritura.Documentos.Add(new DocumentoDePrueba { InstitucionId = institucionA, Titulo = "de A 2" });
            escritura.Documentos.Add(new DocumentoDePrueba { InstitucionId = institucionB, Titulo = "de B" });
            await escritura.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        using var lecturaA = Abrir(ContextoDe(institucionA));
        var deA = await lecturaA.Documentos.Where(d => d.Titulo.StartsWith("de ")).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, deA.Count);
        Assert.All(deA, d => Assert.Equal(institucionA, d.InstitucionId));

        using var lecturaB = Abrir(ContextoDe(institucionB));
        var deB = await lecturaB.Documentos.Where(d => d.Titulo.StartsWith("de ")).ToListAsync(TestContext.Current.CancellationToken);
        var unico = Assert.Single(deB);
        Assert.Equal(institucionB, unico.InstitucionId);
    }

    [Fact]
    public async Task Un_mismo_contexto_cambia_de_institucion_en_cada_consulta()
    {
        var institucionA = Guid.NewGuid();
        var institucionB = Guid.NewGuid();
        using (var escritura = Abrir(ContextoDe(institucionA)))
        {
            escritura.Documentos.Add(new DocumentoDePrueba { InstitucionId = institucionA, Titulo = "cambio A" });
            escritura.Documentos.Add(new DocumentoDePrueba { InstitucionId = institucionB, Titulo = "cambio B" });
            await escritura.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var contexto = ContextoDe(institucionA);
        using var lectura = Abrir(contexto);
        Assert.Equal(institucionA, (await lectura.Documentos.SingleAsync(d => d.Titulo.StartsWith("cambio"), TestContext.Current.CancellationToken)).InstitucionId);

        contexto.FijarInstitucion(institucionB);
        Assert.Equal(institucionB, (await lectura.Documentos.SingleAsync(d => d.Titulo.StartsWith("cambio"), TestContext.Current.CancellationToken)).InstitucionId);
    }

    [Fact]
    public async Task Sin_institucion_fijada_la_consulta_falla_cerrado()
    {
        using var contexto = Abrir(new ContextoDeInstitucion());

        var excepcion = await Assert.ThrowsAsync<InvalidOperationException>(
            () => contexto.Documentos.ToListAsync(TestContext.Current.CancellationToken));
        Assert.Contains("institución fijada", excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task El_ambito_de_plataforma_no_lee_tablas_de_institucion_pero_si_las_de_plataforma()
    {
        var contextoDePlataforma = new ContextoDeInstitucion();
        contextoDePlataforma.FijarPlataforma();
        using var contexto = Abrir(contextoDePlataforma);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => contexto.Documentos.ToListAsync(TestContext.Current.CancellationToken));

        contexto.Parametros.Add(new ParametroDePrueba { NombreDelParametro = "global" });
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        Assert.Contains(
            await contexto.Parametros.ToListAsync(TestContext.Current.CancellationToken),
            p => p.NombreDelParametro == "global");
    }

    [Fact]
    public void Toda_entidad_por_institucion_del_modelo_tiene_filtro_global_y_las_demas_no()
    {
        using var contexto = Abrir(ContextoDe(Guid.NewGuid()));

        var entidades = contexto.Model.GetEntityTypes().ToList();
        var documento = entidades.Single(e => e.ClrType == typeof(DocumentoDePrueba));
        var parametro = entidades.Single(e => e.ClrType == typeof(ParametroDePrueba));

        Assert.NotEmpty(documento.GetDeclaredQueryFilters());
        Assert.Empty(parametro.GetDeclaredQueryFilters());
    }

    private static ContextoDeInstitucion ContextoDe(Guid institucion)
    {
        var contexto = new ContextoDeInstitucion();
        contexto.FijarInstitucion(institucion);
        return contexto;
    }

    private ContextoDeFiltrosDePrueba Abrir(ContextoDeInstitucion contexto)
        => new(new DbContextOptionsBuilder<ContextoDeFiltrosDePrueba>().UseNpgsql(_cadena).Options, contexto, _reloj);

    private async Task<long> ContarAsync(string sql)
    {
        await using var conexion = new NpgsqlConnection(_cadena);
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using var comando = new NpgsqlCommand(sql, conexion);
        return (long)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
