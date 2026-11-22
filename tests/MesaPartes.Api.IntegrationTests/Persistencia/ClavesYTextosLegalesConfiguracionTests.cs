using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Legal;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

/// <summary>T034 con PostgreSQL real: tablas <c>claves_institucion</c> y <c>textos_legales</c> y sus restricciones.</summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class ClavesYTextosLegalesConfiguracionTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private readonly string _nombreBase = "t034_" + Guid.NewGuid().ToString("N");
    private readonly RelojSimulado _reloj = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

    public async ValueTask InitializeAsync()
    {
        await postgres.EjecutarScriptAsync($"CREATE DATABASE {_nombreBase};", TestContext.Current.CancellationToken);
        using var contexto = Abrir();
        await contexto.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // ---------- claves_institucion ----------

    [Fact]
    public async Task Las_columnas_de_claves_institucion_siguen_el_modelo_de_datos()
    {
        Assert.Equal(7, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'claves_institucion' AND column_name IN " +
            "('institucion_id', 'version', 'es_activa', 'dek_envuelta', 'clave_indice_envuelta', 'creada_en', 'retirada_en')"));
        Assert.Equal(1, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'claves_institucion' " +
            "AND column_name = 'retirada_en' AND is_nullable = 'YES'"));
        Assert.Equal(2, await ContarAsync(
            "SELECT count(*) FROM information_schema.key_column_usage WHERE table_name = 'claves_institucion' " +
            "AND constraint_name = 'pk_claves_institucion'"));
    }

    [Fact]
    public async Task Una_institucion_guarda_varias_versiones_y_solo_una_activa()
    {
        var institucion = await CrearInstitucionAsync("claves-uno");
        await GuardarAsync(NuevaClave(institucion, 1, activa: false, retirada: true));
        await GuardarAsync(NuevaClave(institucion, 2, activa: true));
        await GuardarAsync(NuevaClave(institucion, 3, activa: false));

        using var lectura = Abrir();
        var claves = await lectura.Set<ClaveInstitucion>()
            .Where(c => c.InstitucionPropietariaId == institucion)
            .OrderBy(c => c.Version)
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal([1, 2, 3], claves.Select(c => c.Version));
        Assert.Single(claves, c => c.EsActiva);
        Assert.Equal(2, claves.Single(c => c.EsActiva).Version);
    }

    [Fact]
    public async Task No_puede_haber_dos_versiones_activas_de_la_misma_institucion()
    {
        var institucion = await CrearInstitucionAsync("claves-dos");
        await GuardarAsync(NuevaClave(institucion, 1, activa: true));

        var restriccion = await RestriccionQueFallaAsync(NuevaClave(institucion, 2, activa: true));

        Assert.Equal("ux_claves_institucion_activa", restriccion);
    }

    [Fact]
    public async Task Dos_instituciones_pueden_tener_cada_una_su_version_activa()
    {
        var primera = await CrearInstitucionAsync("claves-tres");
        var segunda = await CrearInstitucionAsync("claves-cuatro");

        await GuardarAsync(NuevaClave(primera, 1, activa: true));
        await GuardarAsync(NuevaClave(segunda, 1, activa: true));
    }

    [Fact]
    public async Task Se_rota_la_clave_retirando_la_activa_y_activando_la_nueva()
    {
        var institucion = await CrearInstitucionAsync("claves-cinco");
        await GuardarAsync(NuevaClave(institucion, 1, activa: true));

        using (var contexto = Abrir())
        {
            var anterior = await contexto.Set<ClaveInstitucion>().SingleAsync(
                c => c.InstitucionPropietariaId == institucion && c.Version == 1, TestContext.Current.CancellationToken);
            anterior.EsActiva = false;
            anterior.RetiradaEn = _reloj.AhoraUtc;
            await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await GuardarAsync(NuevaClave(institucion, 2, activa: true));
    }

    [Fact]
    public async Task La_version_se_repite_solo_con_otra_institucion()
    {
        var institucion = await CrearInstitucionAsync("claves-seis");
        await GuardarAsync(NuevaClave(institucion, 1, activa: true));

        Assert.Equal("pk_claves_institucion", await RestriccionQueFallaAsync(NuevaClave(institucion, 1, activa: false)));
    }

    [Fact]
    public async Task Una_clave_exige_una_institucion_existente_una_version_positiva_y_coherencia_de_retiro()
    {
        var sinInstitucion = await ErrorDeBaseAsync(NuevaClave(Guid.NewGuid(), 1, activa: true));
        Assert.Equal("23503", sinInstitucion.SqlState); // clave foránea

        var institucion = await CrearInstitucionAsync("claves-siete");
        Assert.Equal("ck_claves_institucion_version", await RestriccionQueFallaAsync(NuevaClave(institucion, 0, activa: false)));

        var incoherente = NuevaClave(institucion, 1, activa: true);
        incoherente.RetiradaEn = _reloj.AhoraUtc;
        Assert.Equal("ck_claves_institucion_retirada", await RestriccionQueFallaAsync(incoherente));
    }

    [Fact]
    public void ClaveInstitucion_es_de_plataforma_sin_institucion_id_ni_filtro_global()
    {
        using var contexto = Abrir();

        var tipo = contexto.Model.FindEntityType(typeof(ClaveInstitucion))!;

        Assert.False(typeof(IPerteneceAInstitucion).IsAssignableFrom(typeof(ClaveInstitucion)));
        Assert.Null(typeof(ClaveInstitucion).GetProperty("InstitucionId"));
        Assert.Empty(tipo.GetDeclaredQueryFilters());
        Assert.Equal("institucion_id", tipo.FindProperty(nameof(ClaveInstitucion.InstitucionPropietariaId))!.GetColumnName());
    }

    // ---------- textos_legales ----------

    [Fact]
    public async Task Las_columnas_de_textos_legales_siguen_el_modelo_de_datos_y_la_clave_es_uuid_v7()
    {
        Assert.Equal(7, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'textos_legales' AND column_name IN " +
            "('id', 'tipo', 'version', 'titulo', 'contenido', 'contenido_hash', 'vigente_desde')"));

        var texto = NuevoTexto(TextoLegal.TipoDatosPersonales, 1);
        await GuardarAsync(texto);

        Assert.True(Identificadores.EsUuidV7(texto.Id));
    }

    [Fact]
    public async Task Un_texto_legal_es_unico_por_tipo_y_version()
    {
        await GuardarAsync(NuevoTexto(TextoLegal.TipoTerminosNotificacion, 1));

        Assert.Equal(
            "ux_textos_legales_tipo_version",
            await RestriccionQueFallaAsync(NuevoTexto(TextoLegal.TipoTerminosNotificacion, 1)));

        // La misma versión con otro tipo, y otra versión del mismo tipo, sí se aceptan.
        await GuardarAsync(NuevoTexto(TextoLegal.TipoDeclaracionJurada, 1));
        await GuardarAsync(NuevoTexto(TextoLegal.TipoTerminosNotificacion, 2));
    }

    [Fact]
    public async Task La_base_rechaza_un_tipo_de_texto_legal_desconocido_o_una_version_no_positiva()
    {
        Assert.Equal("ck_textos_legales_tipo", await RestriccionQueFallaAsync(NuevoTexto("otro_tipo", 1)));
        Assert.Equal("ck_textos_legales_version", await RestriccionQueFallaAsync(NuevoTexto(TextoLegal.TipoDatosPersonales, 0)));
    }

    [Fact]
    public void TextoLegal_es_de_plataforma_sin_institucion_id_ni_filtro_global()
    {
        using var contexto = Abrir();

        var tipo = contexto.Model.FindEntityType(typeof(TextoLegal))!;

        Assert.False(typeof(IPerteneceAInstitucion).IsAssignableFrom(typeof(TextoLegal)));
        Assert.Empty(tipo.GetDeclaredQueryFilters());
    }

    // ---------- Apoyo ----------

    private static ClaveInstitucion NuevaClave(Guid institucion, int version, bool activa, bool retirada = false) => new()
    {
        InstitucionPropietariaId = institucion,
        Version = version,
        EsActiva = activa,
        DekEnvuelta = [1, 2, 3],
        ClaveIndiceEnvuelta = [4, 5, 6],
        CreadaEn = DateTimeOffset.UtcNow,
        RetiradaEn = retirada ? DateTimeOffset.UtcNow : null,
    };

    private static TextoLegal NuevoTexto(string tipo, int version) => new()
    {
        Tipo = tipo,
        Version = version,
        Titulo = "Título de prueba",
        Contenido = "Contenido de prueba",
        ContenidoHash = new string('a', 64),
        VigenteDesde = DateTimeOffset.UtcNow,
    };

    private async Task<Guid> CrearInstitucionAsync(string subdominio)
    {
        var institucion = new Institucion
        {
            Nombre = "Institución " + subdominio,
            Tipo = Institucion.TipoPrivada,
            Subdominio = subdominio,
            ColorInstitucional = "#1F3A5F",
            CreadaEn = DateTimeOffset.UtcNow,
            ActualizadaEn = DateTimeOffset.UtcNow,
        };
        await GuardarAsync(institucion);
        return institucion.Id;
    }

    private async Task GuardarAsync(object entidad)
    {
        using var contexto = Abrir();
        contexto.Add(entidad);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<string?> RestriccionQueFallaAsync(object entidad)
        => (await ErrorDeBaseAsync(entidad)).ConstraintName;

    private async Task<PostgresException> ErrorDeBaseAsync(object entidad)
    {
        using var contexto = Abrir();
        contexto.Add(entidad);
        var excepcion = await Assert.ThrowsAsync<DbUpdateException>(
            () => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));
        return Assert.IsType<PostgresException>(excepcion.InnerException);
    }

    private MesaPartesDbContext Abrir()
    {
        var contexto = new ContextoDeInstitucion();
        contexto.FijarPlataforma();
        var opciones = new DbContextOptionsBuilder<MesaPartesDbContext>()
            .UseNpgsql(new NpgsqlConnectionStringBuilder(postgres.CadenaDeConexion) { Database = _nombreBase }.ConnectionString)
            .Options;
        return new MesaPartesDbContext(opciones, contexto, _reloj);
    }

    private async Task<long> ContarAsync(string sql)
    {
        await using var conexion = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(postgres.CadenaDeConexion) { Database = _nombreBase }.ConnectionString);
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using var comando = new NpgsqlCommand(sql, conexion);
        return (long)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
