using MesaPartes.Api.IntegrationTests.Soporte;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

/// <summary>
/// T032 con PostgreSQL real: la función <c>resolver_subdominio</c> con una tabla <c>instituciones</c> mínima de prueba (la
/// real llega con T033 y T038). Comprueba el resultado, los privilegios y que la función sea <c>SECURITY DEFINER</c>
/// con <c>search_path</c> fijo.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class ResolverSubdominioTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private readonly string _nombreBase = "t032_" + Guid.NewGuid().ToString("N");
    private readonly Guid _activa = Guid.NewGuid();
    private readonly Guid _desactivada = Guid.NewGuid();

    public async ValueTask InitializeAsync()
    {
        await postgres.CrearBaseConRolesAsync(_nombreBase, TestContext.Current.CancellationToken);

        // El migrador es dueño de la tabla y de la función, como en la migración real.
        await EjecutarAsync(
            RolDeBaseDeDatos.Migrador,
            $"""
            CREATE TABLE instituciones (id uuid PRIMARY KEY, subdominio text NOT NULL UNIQUE, estado text NOT NULL, nombre text NOT NULL);
            INSERT INTO instituciones VALUES ('{_activa}', 'unmsm', 'activa', 'Nombre que la función no debe devolver');
            INSERT INTO instituciones VALUES ('{_desactivada}', 'cerrada', 'desactivada', 'Otra institución');
            """);
        await EjecutarAsync(RolDeBaseDeDatos.Migrador, AccesorioPostgres.LeerScript("resolver_subdominio.sql"));
    }

    public async ValueTask DisposeAsync() => await postgres.EliminarBaseAsync(_nombreBase);

    [Fact]
    public async Task Resuelve_una_institucion_activa_y_devuelve_solo_lo_imprescindible()
    {
        var filas = await ResolverAsync(RolDeBaseDeDatos.Aplicacion, "unmsm");

        var fila = Assert.Single(filas);
        Assert.Equal(_activa, fila.Id);
        Assert.Equal("activa", fila.Estado);
        Assert.True(fila.EsVigente);
        Assert.Equal("unmsm", fila.SubdominioVigente);
        Assert.Equal(4, await ColumnasDevueltasAsync());
    }

    [Fact]
    public async Task Una_institucion_desactivada_se_resuelve_con_su_estado()
    {
        var fila = Assert.Single(await ResolverAsync(RolDeBaseDeDatos.Aplicacion, "cerrada"));

        Assert.Equal(_desactivada, fila.Id);
        Assert.Equal("desactivada", fila.Estado);
    }

    [Theory]
    [InlineData("UNMSM")]
    [InlineData("UnMsm")]
    public async Task La_busqueda_no_distingue_mayusculas(string subdominio)
    {
        Assert.Single(await ResolverAsync(RolDeBaseDeDatos.Aplicacion, subdominio));
    }

    [Theory]
    [InlineData("inexistente")]
    [InlineData("")]
    [InlineData("unms")]
    [InlineData("unmsm' OR '1'='1")]
    public async Task Un_subdominio_desconocido_o_malicioso_no_devuelve_filas(string subdominio)
    {
        Assert.Empty(await ResolverAsync(RolDeBaseDeDatos.Aplicacion, subdominio));
    }

    [Fact]
    public async Task Es_security_definer_con_search_path_fijo()
    {
        Assert.Equal(1, await ContarAsync(
            "SELECT count(*) FROM pg_proc WHERE proname = 'resolver_subdominio' AND prosecdef " +
            "AND proconfig::text LIKE '%search_path=public, pg_temp%'"));
    }

    [Fact]
    public async Task Solo_la_aplicacion_puede_ejecutarla()
    {
        var excepcion = await Assert.ThrowsAsync<PostgresException>(
            () => ResolverAsync(RolDeBaseDeDatos.Hangfire, "unmsm"));

        Assert.Equal("42501", excepcion.SqlState);
    }

    [Fact]
    public async Task El_script_se_puede_ejecutar_otra_vez()
    {
        await EjecutarAsync(RolDeBaseDeDatos.Migrador, AccesorioPostgres.LeerScript("resolver_subdominio.sql"));

        Assert.Single(await ResolverAsync(RolDeBaseDeDatos.Aplicacion, "unmsm"));
    }

    // ---------- Apoyo ----------

    private sealed record Fila(Guid Id, string Estado, bool EsVigente, string SubdominioVigente);

    private async Task<List<Fila>> ResolverAsync(RolDeBaseDeDatos rol, string subdominio)
    {
        await using var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(_nombreBase, rol));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using var comando = new NpgsqlCommand(
            "SELECT institucion_id, estado, es_vigente, subdominio_vigente FROM resolver_subdominio(@s)", conexion);
        comando.Parameters.AddWithValue("s", subdominio);
        await using var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var filas = new List<Fila>();
        while (await lector.ReadAsync(TestContext.Current.CancellationToken))
        {
            filas.Add(new Fila(lector.GetGuid(0), lector.GetString(1), lector.GetBoolean(2), lector.GetString(3)));
        }

        return filas;
    }

    private async Task<int> ColumnasDevueltasAsync()
    {
        await using var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Aplicacion));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using var comando = new NpgsqlCommand("SELECT * FROM resolver_subdominio('unmsm')", conexion);
        await using var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        return lector.FieldCount;
    }

    private async Task EjecutarAsync(RolDeBaseDeDatos rol, string sql)
    {
        await using var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(_nombreBase, rol));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using var comando = new NpgsqlCommand(sql, conexion);
        await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private async Task<long> ContarAsync(string sql)
    {
        await using var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Propietario));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using var comando = new NpgsqlCommand(sql, conexion);
        return (long)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
