using MesaPartes.Api.IntegrationTests.Aislamiento;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Infrastructure.Persistencia;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

/// <summary>
/// T214 (RNF-18, RNF-25, FR-230): los ayudantes de migración del módulo 2 con PostgreSQL real y el rol de la aplicación. Una
/// tabla de solo inserción deja <c>INSERT</c> y <c>SELECT</c> pero no <c>UPDATE</c>, <c>DELETE</c> ni <c>TRUNCATE</c>; una tabla
/// con RLS forzado no muestra ni acepta filas sin la institución en el contexto (falla cerrada). Fallan hasta que T215 cree
/// <see cref="AyudantesDeMigracion"/>.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class AyudantesDeMigracionTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private readonly string _nombreBase = "t214_" + Guid.NewGuid().ToString("N");
    private readonly Guid _institucionA = Guid.NewGuid();
    private readonly Guid _institucionB = Guid.NewGuid();

    public async ValueTask InitializeAsync()
    {
        await EsquemaInicial.PrepararAsync(postgres, _nombreBase, TestContext.Current.CancellationToken);

        // Las dos tablas de prueba las crea el migrador, como las migraciones reales, y se les aplican los ayudantes.
        await using var migrador = await AbrirAsync(RolDeBaseDeDatos.Migrador);
        foreach (var tabla in new[] { "prueba_solo_insercion", "prueba_editable" })
        {
            await EjecutarAsync(migrador, $"CREATE TABLE {tabla} (id uuid PRIMARY KEY, institucion_id uuid NOT NULL, texto text NOT NULL)");
        }

        await EjecutarAsync(migrador, AyudantesDeMigracion.TablaDeSoloInsercionSql("prueba_solo_insercion"));
        await EjecutarAsync(migrador, AyudantesDeMigracion.TablaConRlsSql("prueba_editable"));
    }

    public async ValueTask DisposeAsync() => await postgres.EliminarBaseAsync(_nombreBase);

    // ---------- solo inserción ----------

    [Fact]
    public async Task La_aplicacion_puede_insertar_y_leer_en_una_tabla_de_solo_insercion()
    {
        await using var comoA = await AbrirComoAplicacionAsync(_institucionA);

        Assert.Equal(1, await EjecutarAsync(comoA, "INSERT INTO prueba_solo_insercion VALUES (gen_random_uuid(), @i, 'uno')", ("i", _institucionA)));
        Assert.Equal(1, await EscalarAsync(comoA, "SELECT count(*) FROM prueba_solo_insercion"));
    }

    [Theory]
    [InlineData("UPDATE prueba_solo_insercion SET texto = 'cambiado'")]
    [InlineData("DELETE FROM prueba_solo_insercion")]
    [InlineData("TRUNCATE prueba_solo_insercion")]
    public async Task La_aplicacion_no_puede_actualizar_borrar_ni_vaciar_una_tabla_de_solo_insercion(string sql)
    {
        await using var comoA = await AbrirComoAplicacionAsync(_institucionA);
        await EjecutarAsync(comoA, "INSERT INTO prueba_solo_insercion VALUES (gen_random_uuid(), @i, 'uno')", ("i", _institucionA));

        var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(comoA, sql));

        Assert.Equal("42501", error.SqlState); // permiso denegado, no «0 filas»
    }

    [Fact]
    public async Task Una_tabla_de_solo_insercion_tambien_aisla_por_institucion()
    {
        await using var comoA = await AbrirComoAplicacionAsync(_institucionA);
        await EjecutarAsync(comoA, "INSERT INTO prueba_solo_insercion VALUES (gen_random_uuid(), @i, 'de A')", ("i", _institucionA));

        await using var comoB = await AbrirComoAplicacionAsync(_institucionB);
        Assert.Equal(0, await EscalarAsync(comoB, "SELECT count(*) FROM prueba_solo_insercion"));
        var ajena = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            comoB, "INSERT INTO prueba_solo_insercion VALUES (gen_random_uuid(), @i, 'intruso')", ("i", _institucionA)));
        Assert.Equal("42501", ajena.SqlState);
    }

    // ---------- RLS forzado y falla cerrada ----------

    [Fact]
    public async Task Una_tabla_con_RLS_tiene_el_aislamiento_habilitado_y_forzado_con_su_politica()
    {
        await using var propietario = await AbrirAsync(RolDeBaseDeDatos.Propietario);

        foreach (var tabla in new[] { "prueba_solo_insercion", "prueba_editable" })
        {
            Assert.Equal(1, await EscalarAsync(
                propietario,
                $"SELECT count(*) FROM pg_class c WHERE c.relname = '{tabla}' AND c.relrowsecurity AND c.relforcerowsecurity " +
                $"AND EXISTS (SELECT 1 FROM pg_policies p WHERE p.tablename = '{tabla}' AND p.qual LIKE '%app.institucion_id%' AND p.with_check LIKE '%app.institucion_id%')"));
        }
    }

    [Fact]
    public async Task Sin_la_variable_de_institucion_la_aplicacion_no_ve_ni_inserta_nada_falla_cerrada()
    {
        await using var comoA = await AbrirComoAplicacionAsync(_institucionA);
        await EjecutarAsync(comoA, "INSERT INTO prueba_editable VALUES (gen_random_uuid(), @i, 'uno')", ("i", _institucionA));

        await using var sinContexto = await AbrirAsync(RolDeBaseDeDatos.Aplicacion);

        Assert.Equal(0, await EscalarAsync(sinContexto, "SELECT count(*) FROM prueba_editable"));
        var insercion = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            sinContexto, "INSERT INTO prueba_editable VALUES (gen_random_uuid(), @i, 'sin contexto')", ("i", _institucionA)));
        Assert.Equal("42501", insercion.SqlState);
    }

    [Fact]
    public async Task Una_tabla_con_RLS_que_no_es_de_solo_insercion_si_permite_actualizar_la_propia_institucion()
    {
        await using var comoA = await AbrirComoAplicacionAsync(_institucionA);
        await EjecutarAsync(comoA, "INSERT INTO prueba_editable VALUES (gen_random_uuid(), @i, 'uno')", ("i", _institucionA));

        Assert.Equal(1, await EjecutarAsync(comoA, "UPDATE prueba_editable SET texto = 'cambiado'"));

        await using var comoB = await AbrirComoAplicacionAsync(_institucionB);
        Assert.Equal(0, await EjecutarAsync(comoB, "UPDATE prueba_editable SET texto = 'robado'")); // las filas de A no son visibles
    }

    // ---------- validación de nombres ----------

    [Theory]
    [InlineData("tabla; DROP TABLE usuarios")]
    [InlineData("\"tabla\"")]
    [InlineData("")]
    [InlineData("Tabla")]
    public void Un_nombre_de_tabla_que_no_es_un_identificador_simple_se_rechaza(string tabla)
    {
        Assert.Throws<ArgumentException>(() => AyudantesDeMigracion.TablaDeSoloInsercionSql(tabla));
        Assert.Throws<ArgumentException>(() => AyudantesDeMigracion.TablaConRlsSql(tabla));
    }

    // ---------- ayudantes ----------

    private async Task<NpgsqlConnection> AbrirAsync(RolDeBaseDeDatos rol)
    {
        var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(_nombreBase, rol));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        return conexion;
    }

    private async Task<NpgsqlConnection> AbrirComoAplicacionAsync(Guid institucion)
    {
        var conexion = await AbrirAsync(RolDeBaseDeDatos.Aplicacion);
        await EjecutarAsync(
            conexion,
            "SELECT set_config('app.contexto', 'institucion', false), set_config('app.institucion_id', @i, false)",
            ("i", institucion.ToString("D")));
        return conexion;
    }

    private static async Task<int> EjecutarAsync(NpgsqlConnection conexion, string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var comando = Crear(conexion, sql, parametros);
        return await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<long> EscalarAsync(NpgsqlConnection conexion, string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var comando = Crear(conexion, sql, parametros);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static NpgsqlCommand Crear(NpgsqlConnection conexion, string sql, (string Nombre, object Valor)[] parametros)
    {
        var comando = new NpgsqlCommand(sql, conexion);
        foreach (var (nombre, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nombre, valor);
        }

        return comando;
    }
}
