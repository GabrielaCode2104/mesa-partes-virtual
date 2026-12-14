using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Application.Instituciones;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

/// <summary>T033 con PostgreSQL real: la tabla <c>instituciones</c>, su subdominio único y sus restricciones CHECK.</summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class InstitucionConfiguracionTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private readonly string _nombreBase = "t033_" + Guid.NewGuid().ToString("N");
    private readonly RelojSimulado _reloj = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

    public async ValueTask InitializeAsync()
    {
        await postgres.EjecutarScriptAsync($"CREATE DATABASE {_nombreBase};", TestContext.Current.CancellationToken);
        using var contexto = Abrir();
        await contexto.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task La_tabla_y_las_columnas_siguen_el_modelo_de_datos_en_snake_case()
    {
        Assert.Equal(9, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'instituciones' AND column_name IN " +
            "('id', 'nombre', 'tipo', 'subdominio', 'estado', 'logotipo_clave', 'color_institucional', 'creada_en', 'actualizada_en')"));
        Assert.Equal(1, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'instituciones' " +
            "AND column_name = 'logotipo_clave' AND is_nullable = 'YES'"));
        Assert.Equal(0, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'instituciones' AND column_name = 'institucion_id'"));
    }

    [Fact]
    public async Task Una_institucion_valida_se_guarda_con_clave_uuid_v7()
    {
        using var contexto = Abrir();
        var institucion = NuevaInstitucion("unmsm");
        contexto.Add(institucion);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.True(Identificadores.EsUuidV7(institucion.Id));
        using var lectura = Abrir();
        var leida = await lectura.Set<Institucion>().SingleAsync(i => i.Subdominio == "unmsm", TestContext.Current.CancellationToken);
        Assert.Equal(institucion.Id, leida.Id);
        Assert.Equal("#8B1A1A", leida.ColorInstitucional);
        Assert.Null(leida.LogotipoClave);
    }

    [Fact]
    public async Task El_subdominio_es_unico()
    {
        await GuardarAsync(NuevaInstitucion("repetido"));

        var restriccion = await RestriccionQueFallaAsync(NuevaInstitucion("repetido"));

        Assert.Equal("ux_instituciones_subdominio", restriccion);
    }

    [Theory]
    [InlineData("www")]
    [InlineData("api")]
    [InlineData("admin")]
    [InlineData("app")]
    [InlineData("mail")]
    [InlineData("static")]
    [InlineData("status")]
    [InlineData("correo")]
    public async Task La_base_rechaza_los_nombres_reservados_aunque_el_dominio_no_lo_hiciera(string reservado)
    {
        Assert.Equal("ck_instituciones_subdominio_no_reservado", await RestriccionQueFallaAsync(NuevaInstitucion(reservado)));
    }

    [Fact]
    public void La_restriccion_cubre_exactamente_los_nombres_reservados_de_la_aplicacion()
    {
        Assert.Equal(8, AnalizadorDeAnfitrion.NombresReservados.Count);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("-abc")]
    [InlineData("abc-")]
    [InlineData("ABC")]
    [InlineData("a_bc")]
    [InlineData("con espacio")]
    public async Task La_base_rechaza_un_subdominio_con_formato_invalido(string subdominio)
    {
        Assert.Equal("ck_instituciones_subdominio_formato", await RestriccionQueFallaAsync(NuevaInstitucion(subdominio)));
    }

    [Fact]
    public async Task Un_subdominio_de_31_caracteres_no_cabe_en_la_columna()
    {
        var error = await ErrorDeBaseAsync(NuevaInstitucion(new string('a', 31)));

        Assert.Equal("22001", error.SqlState); // valor demasiado largo para varchar(30)
    }

    [Fact]
    public async Task Un_subdominio_de_30_caracteres_y_uno_de_3_son_validos()
    {
        await GuardarAsync(NuevaInstitucion(new string('a', 30)));
        await GuardarAsync(NuevaInstitucion("abc"));
    }

    [Fact]
    public async Task La_base_rechaza_un_tipo_estado_color_o_nombre_invalidos()
    {
        var tipo = NuevaInstitucion("tipo-malo");
        tipo.Tipo = "mixta";
        Assert.Equal("ck_instituciones_tipo", await RestriccionQueFallaAsync(tipo));

        var estado = NuevaInstitucion("estado-malo");
        estado.Estado = "suspendida";
        Assert.Equal("ck_instituciones_estado", await RestriccionQueFallaAsync(estado));

        var color = NuevaInstitucion("color-malo");
        color.ColorInstitucional = "rojo";
        Assert.Equal("ck_instituciones_color_institucional", await RestriccionQueFallaAsync(color));

        var corto = NuevaInstitucion("nombre-corto");
        corto.Nombre = "ab";
        Assert.Equal("ck_instituciones_nombre_longitud", await RestriccionQueFallaAsync(corto));
    }

    [Fact]
    public void La_entidad_de_plataforma_no_tiene_institucion_id_ni_filtro_global()
    {
        using var contexto = Abrir();

        var tipo = contexto.Model.FindEntityType(typeof(Institucion))!;

        Assert.False(typeof(IPerteneceAInstitucion).IsAssignableFrom(typeof(Institucion)));
        Assert.Empty(tipo.GetDeclaredQueryFilters());
        Assert.Null(typeof(Institucion).GetProperty("InstitucionId"));
    }

    // ---------- Apoyo ----------

    private static Institucion NuevaInstitucion(string subdominio) => new()
    {
        Nombre = "Universidad de prueba " + subdominio,
        Tipo = Institucion.TipoPublica,
        Subdominio = subdominio,
        Estado = Institucion.EstadoActiva,
        ColorInstitucional = "#8B1A1A",
        CreadaEn = DateTimeOffset.UtcNow,
        ActualizadaEn = DateTimeOffset.UtcNow,
    };

    private async Task GuardarAsync(Institucion institucion)
    {
        using var contexto = Abrir();
        contexto.Add(institucion);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<string?> RestriccionQueFallaAsync(Institucion institucion)
        => (await ErrorDeBaseAsync(institucion)).ConstraintName;

    private async Task<PostgresException> ErrorDeBaseAsync(Institucion institucion)
    {
        using var contexto = Abrir();
        contexto.Add(institucion);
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
