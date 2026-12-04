using MesaPartes.Api.IntegrationTests.Soporte;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Aislamiento;

/// <summary>
/// T029: aislamiento a nivel de base de datos (Row-Level Security) sobre el esquema real con el rol de aplicación
/// <c>mpv_app</c> y SQL directo, sin filtros de EF Core. Se escribieron antes de la migración; T038 retiró su Skip y
/// ahora pasan (R-02, FR-033, RNF-13).
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class RlsTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private readonly string _nombreBase = "t029_" + Guid.NewGuid().ToString("N");
    private readonly Guid _institucionA = Guid.NewGuid();
    private readonly Guid _institucionB = Guid.NewGuid();

    public async ValueTask InitializeAsync()
    {
        await EsquemaInicial.PrepararAsync(postgres, _nombreBase, TestContext.Current.CancellationToken);
        await EsquemaInicial.SembrarInvitacionAsync(postgres, _nombreBase, _institucionA, TestContext.Current.CancellationToken);
        await EsquemaInicial.SembrarInvitacionAsync(postgres, _nombreBase, _institucionB, TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync() => await postgres.EliminarBaseAsync(_nombreBase);

    [Fact]
    public async Task Toda_tabla_con_institucion_id_obligatorio_tiene_RLS_habilitado_forzado_y_politica()
    {
        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Propietario);
        var tablas = await LeerColumnaAsync(
            conexion,
            "SELECT table_name FROM information_schema.columns WHERE table_schema = 'public' " +
            "AND column_name = 'institucion_id' AND is_nullable = 'NO' " +
            // Tablas de plataforma con institucion_id: no se aíslan por la variable de sesión, llevan su propio rol y política (P021, P022).
            "AND table_name NOT IN ('claves_institucion') ORDER BY table_name");
        Assert.NotEmpty(tablas); // la regla no puede pasar de forma vacía

        foreach (var tabla in tablas)
        {
            var sinProteccion = await EscalarAsync(
                conexion,
                $"SELECT count(*) FROM pg_class c WHERE c.relname = '{tabla}' AND c.relkind = 'r' " +
                "AND c.relrowsecurity AND c.relforcerowsecurity " +
                $"AND EXISTS (SELECT 1 FROM pg_policies p WHERE p.tablename = '{tabla}' AND p.qual LIKE '%app.institucion_id%' " +
                "AND p.with_check LIKE '%app.institucion_id%')");
            Assert.True(sinProteccion == 1, $"La tabla {tabla} no tiene RLS forzado con su política de aislamiento.");
        }
    }

    [Fact]
    public async Task Con_la_variable_de_otra_institucion_no_se_lee_ni_se_escribe_sobre_filas_ajenas()
    {
        await using var comoB = await AbrirComoAplicacionAsync(_institucionB);

        // Lectura cruzada: ninguna fila de la institución A es visible, ni pidiéndola por su identificador.
        Assert.Equal(0, await EscalarAsync(comoB, "SELECT count(*) FROM invitaciones WHERE institucion_id = @a", ("a", _institucionA)));
        Assert.Equal(1, await EscalarAsync(comoB, "SELECT count(*) FROM invitaciones"));

        // Escritura cruzada: modificar o borrar filas de A no afecta a ninguna; insertar una fila de A viola WITH CHECK.
        Assert.Equal(0, await EjecutarAsync(comoB, "UPDATE invitaciones SET rol = 'otro' WHERE institucion_id = @a", ("a", _institucionA)));
        Assert.Equal(0, await EjecutarAsync(comoB, "DELETE FROM invitaciones WHERE institucion_id = @a", ("a", _institucionA)));
        var intento = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            comoB,
            "INSERT INTO invitaciones (id, institucion_id, nombres, correo, correo_idx, rol, token_hash, expira_en, creada_por) " +
            "VALUES (gen_random_uuid(), @a, '\\x00'::bytea, '\\x00'::bytea, 'i', 'administrador_institucion', gen_random_uuid()::text, now(), gen_random_uuid())",
            ("a", _institucionA)));
        Assert.Equal("42501", intento.SqlState);

        // Un cambio de institucion_id hacia otra institución también viola WITH CHECK.
        var traspaso = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            comoB, "UPDATE invitaciones SET institucion_id = @a", ("a", _institucionA)));
        Assert.Equal("42501", traspaso.SqlState);
    }

    [Fact]
    public async Task Sin_variable_de_institucion_la_aplicacion_no_ve_ninguna_fila()
    {
        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Aplicacion);

        Assert.Equal(0, await EscalarAsync(conexion, "SELECT count(*) FROM invitaciones"));
    }

    [Fact]
    public async Task El_contexto_de_plataforma_no_lee_las_tablas_de_institucion()
    {
        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Aplicacion);
        await EjecutarAsync(conexion, "SELECT set_config('app.contexto', 'plataforma', false), set_config('app.institucion_id', '', false)");

        Assert.Equal(0, await EscalarAsync(conexion, "SELECT count(*) FROM invitaciones"));

        // Aunque la variable de institución estuviera puesta, el contexto de plataforma no pasa la política.
        await EjecutarAsync(
            conexion, "SELECT set_config('app.institucion_id', @a, false)", ("a", _institucionA.ToString("D")));
        Assert.Equal(0, await EscalarAsync(conexion, "SELECT count(*) FROM invitaciones"));
    }

    [Fact]
    public async Task La_variable_no_sobrevive_entre_solicitudes_del_grupo_de_conexiones()
    {
        // Un grupo de una sola conexión física obliga a que la segunda solicitud reutilice la primera.
        var cadena = new NpgsqlConnectionStringBuilder(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Aplicacion))
        {
            Pooling = true,
            MaxPoolSize = 1,
            MinPoolSize = 0,
        }.ConnectionString;

        await using (var primera = new NpgsqlConnection(cadena))
        {
            await primera.OpenAsync(TestContext.Current.CancellationToken);
            await EjecutarAsync(primera, "SELECT set_config('app.contexto', 'institucion', false), set_config('app.institucion_id', @a, false)", ("a", _institucionA.ToString("D")));
            Assert.Equal(1, await EscalarAsync(primera, "SELECT count(*) FROM invitaciones"));
        }

        await using var segunda = new NpgsqlConnection(cadena);
        await segunda.OpenAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, await EscalarAsync(segunda, "SELECT count(*) FROM invitaciones"));
        Assert.Equal(
            string.Empty,
            await TextoAsync(segunda, "SELECT coalesce(current_setting('app.institucion_id', true), '')"));
    }

    // ---------- Apoyo ----------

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
        return (long)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    private static async Task<string> TextoAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = Crear(conexion, sql, []);
        return (string)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    private static async Task<List<string>> LeerColumnaAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = Crear(conexion, sql, []);
        await using var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var valores = new List<string>();
        while (await lector.ReadAsync(TestContext.Current.CancellationToken))
        {
            valores.Add(lector.GetString(0));
        }

        return valores;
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
