using MesaPartes.Api.IntegrationTests.Soporte;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Aislamiento;

/// <summary>
/// T038 (P022): el rol de la API (<c>mpv_app</c>) y el de Hangfire no tienen ningún permiso sobre
/// <c>claves_institucion</c>; solo el rol del servicio de cifrado (<c>mpv_cifrado</c>) puede leerla e insertar
/// (R-05, data-model «RLS»). También comprueba el RLS de las tablas con institución opcional y de los tokens de Identity,
/// y que los textos legales solo se escriben por migraciones.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class PermisosDeClavesTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string PermisoDenegado = "42501";

    private readonly string _nombreBase = "t038_" + Guid.NewGuid().ToString("N");
    private readonly Guid _institucionA = Guid.CreateVersion7();
    private readonly Guid _institucionB = Guid.CreateVersion7();
    private readonly Guid _usuarioDeA = Guid.CreateVersion7();
    private readonly Guid _usuarioDeB = Guid.CreateVersion7();
    private readonly Guid _superadministrador = Guid.CreateVersion7();

    public async ValueTask InitializeAsync()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        await EsquemaInicial.PrepararAsync(postgres, _nombreBase, cancelacion);
        await postgres.EjecutarEnBaseAsync(
            _nombreBase,
            $"""
            SET session_replication_role = replica;
            {SembrarInstitucion(_institucionA, "permisos-a")}
            {SembrarInstitucion(_institucionB, "permisos-b")}
            INSERT INTO claves_institucion (institucion_id, version, es_activa, dek_envuelta, clave_indice_envuelta, creada_en)
            VALUES ('{_institucionA}', 1, true, '\x0102', '\x0304', now());
            {SembrarUsuario(_usuarioDeA, _institucionA, "dni-a")}
            {SembrarUsuario(_usuarioDeB, _institucionB, "dni-b")}
            {SembrarUsuario(_superadministrador, null, "dni-s")}
            INSERT INTO tokens_usuario (usuario_id, proveedor, nombre, valor)
            VALUES ('{_usuarioDeA}', 'p', 'a', 'x'), ('{_usuarioDeB}', 'p', 'b', 'y');
            INSERT INTO textos_legales (id, tipo, version, titulo, contenido, contenido_hash, vigente_desde)
            VALUES (gen_random_uuid(), 'datos_personales', 5, 't', 'c', 'h', now());
            """,
            cancelacion);
    }

    public async ValueTask DisposeAsync() => await postgres.EliminarBaseAsync(_nombreBase);

    // ---------- claves_institucion ----------

    [Theory]
    [InlineData(RolDeBaseDeDatos.Aplicacion)]
    [InlineData(RolDeBaseDeDatos.Hangfire)]
    public async Task La_API_y_Hangfire_no_tienen_ningun_permiso_sobre_claves_institucion(RolDeBaseDeDatos rol)
    {
        await using var conexion = await AbrirAsync(rol);

        await AfirmarPermisoDenegadoAsync(conexion, "SELECT count(*) FROM claves_institucion");
        await AfirmarPermisoDenegadoAsync(
            conexion,
            "INSERT INTO claves_institucion (institucion_id, version, es_activa, dek_envuelta, clave_indice_envuelta, creada_en) " +
            "VALUES (gen_random_uuid(), 1, true, '\\x01', '\\x02', now())");
        await AfirmarPermisoDenegadoAsync(conexion, "UPDATE claves_institucion SET es_activa = false");
        await AfirmarPermisoDenegadoAsync(conexion, "DELETE FROM claves_institucion");
    }

    [Fact]
    public async Task Solo_el_rol_del_servicio_de_cifrado_lee_e_inserta_claves_y_no_las_modifica_ni_las_borra()
    {
        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Cifrado);

        Assert.Equal(1, await EscalarAsync(conexion, "SELECT count(*) FROM claves_institucion"));
        Assert.Equal(1, await EjecutarAsync(
            conexion,
            "INSERT INTO claves_institucion (institucion_id, version, es_activa, dek_envuelta, clave_indice_envuelta, creada_en) " +
            $"VALUES ('{_institucionB}', 1, true, '\\x01', '\\x02', now())"));

        await AfirmarPermisoDenegadoAsync(conexion, "UPDATE claves_institucion SET es_activa = false");
        await AfirmarPermisoDenegadoAsync(conexion, "DELETE FROM claves_institucion");
    }

    [Fact]
    public async Task El_rol_del_servicio_de_cifrado_no_tiene_acceso_a_las_tablas_de_la_aplicacion()
    {
        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Cifrado);

        await AfirmarPermisoDenegadoAsync(conexion, "SELECT count(*) FROM usuarios");
        await AfirmarPermisoDenegadoAsync(conexion, "SELECT count(*) FROM invitaciones");
    }

    [Fact]
    public async Task Aunque_a_la_API_se_le_concediera_el_permiso_la_politica_RLS_no_le_deja_ver_ninguna_clave()
    {
        await postgres.EjecutarEnBaseAsync(_nombreBase, "GRANT SELECT ON claves_institucion TO mpv_app;", TestContext.Current.CancellationToken);
        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Aplicacion);

        Assert.Equal(0, await EscalarAsync(conexion, "SELECT count(*) FROM claves_institucion"));
    }

    [Fact]
    public async Task Volver_a_aplicar_roles_sql_no_devuelve_permisos_de_claves_a_la_API()
    {
        await postgres.AplicarRolesAsync(_nombreBase, TestContext.Current.CancellationToken);
        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Aplicacion);

        await AfirmarPermisoDenegadoAsync(conexion, "SELECT count(*) FROM claves_institucion");
    }

    // ---------- RLS de institución opcional y de tokens ----------

    [Theory]
    [InlineData("usuarios")]
    [InlineData("sesiones")]
    [InlineData("mensajes_salientes")]
    public async Task Las_tablas_con_institucion_opcional_tienen_RLS_forzado_y_politica(string tabla)
    {
        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Propietario);

        Assert.Equal(1, await EscalarAsync(
            conexion,
            $"SELECT count(*) FROM pg_class c WHERE c.relname = '{tabla}' AND c.relrowsecurity AND c.relforcerowsecurity " +
            $"AND EXISTS (SELECT 1 FROM pg_policies p WHERE p.tablename = '{tabla}' AND p.qual LIKE '%app.institucion_id%' " +
            "AND p.qual LIKE '%IS NULL%' AND p.with_check LIKE '%IS NULL%')"));
    }

    [Fact]
    public async Task Una_institucion_solo_ve_sus_usuarios_y_la_plataforma_solo_los_superadministradores()
    {
        await using (var comoA = await AbrirComoAsync("institucion", _institucionA))
        {
            Assert.Equal(1, await EscalarAsync(comoA, "SELECT count(*) FROM usuarios"));
            Assert.Equal(_usuarioDeA, await IdAsync(comoA, "SELECT id FROM usuarios"));
        }

        await using (var comoPlataforma = await AbrirComoAsync("plataforma", null))
        {
            Assert.Equal(1, await EscalarAsync(comoPlataforma, "SELECT count(*) FROM usuarios"));
            Assert.Equal(_superadministrador, await IdAsync(comoPlataforma, "SELECT id FROM usuarios"));
        }

        await using var sinContexto = await AbrirAsync(RolDeBaseDeDatos.Aplicacion);
        Assert.Equal(0, await EscalarAsync(sinContexto, "SELECT count(*) FROM usuarios"));
    }

    [Fact]
    public async Task Una_institucion_no_puede_crear_cuentas_de_otra_ni_de_plataforma()
    {
        await using var comoA = await AbrirComoAsync("institucion", _institucionA);

        var haciaOtra = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            comoA, $"UPDATE usuarios SET institucion_id = '{_institucionB}'"));
        Assert.Equal(PermisoDenegado, haciaOtra.SqlState);

        var haciaPlataforma = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            comoA, "UPDATE usuarios SET institucion_id = NULL, es_superadministrador = true"));
        Assert.Equal(PermisoDenegado, haciaPlataforma.SqlState);
    }

    [Fact]
    public async Task Los_tokens_de_Identity_solo_son_visibles_para_el_usuario_visible_de_su_institucion()
    {
        await using (var comoA = await AbrirComoAsync("institucion", _institucionA))
        {
            Assert.Equal(1, await EscalarAsync(comoA, "SELECT count(*) FROM tokens_usuario"));
            Assert.Equal(0, await EscalarAsync(comoA, $"SELECT count(*) FROM tokens_usuario WHERE usuario_id = '{_usuarioDeB}'"));
        }

        await using var sinContexto = await AbrirAsync(RolDeBaseDeDatos.Aplicacion);
        Assert.Equal(0, await EscalarAsync(sinContexto, "SELECT count(*) FROM tokens_usuario"));
    }

    // ---------- textos_legales ----------

    [Fact]
    public async Task Los_textos_legales_se_leen_pero_la_aplicacion_no_los_escribe()
    {
        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Aplicacion);

        // Los tres textos provisionales de la versión 1 (T095) más el que siembra esta prueba.
        Assert.Equal(4, await EscalarAsync(conexion, "SELECT count(*) FROM textos_legales"));
        await AfirmarPermisoDenegadoAsync(
            conexion,
            "INSERT INTO textos_legales (id, tipo, version, titulo, contenido, contenido_hash, vigente_desde) " +
            "VALUES (gen_random_uuid(), 'datos_personales', 2, 't', 'c', 'h', now())");
        await AfirmarPermisoDenegadoAsync(conexion, "UPDATE textos_legales SET titulo = 'otro'");
        await AfirmarPermisoDenegadoAsync(conexion, "DELETE FROM textos_legales");
    }

    // ---------- Apoyo ----------

    private static string SembrarInstitucion(Guid id, string subdominio) => $"""
        INSERT INTO instituciones (id, nombre, tipo, subdominio, estado, color_institucional, creada_en, actualizada_en)
        VALUES ('{id}', 'Institución {subdominio}', 'publica', '{subdominio}', 'activa', '#1F3A5F', now(), now());
        """;

    private static string SembrarUsuario(Guid id, Guid? institucion, string dniIdx)
    {
        var institucionSql = institucion is null ? "NULL" : $"'{institucion}'";
        var superadmin = institucion is null ? "true" : "false";
        return $"""
            INSERT INTO usuarios (id, institucion_id, dni_idx, correo_idx, dni, nombres, correo, celular, correo_verificado,
                celular_verificado, segundo_factor_activo, intentos_fallidos, estado, es_superadministrador, creado_en)
            VALUES ('{id}', {institucionSql}, '{dniIdx}', 'c-{dniIdx}', '\x01', '\x02', '\x03', '\x04', false, false, false, 0,
                'activo', {superadmin}, now());
            """;
    }

    private async Task<NpgsqlConnection> AbrirAsync(RolDeBaseDeDatos rol)
    {
        var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(_nombreBase, rol));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        return conexion;
    }

    private async Task<NpgsqlConnection> AbrirComoAsync(string contexto, Guid? institucion)
    {
        var conexion = await AbrirAsync(RolDeBaseDeDatos.Aplicacion);
        await using var comando = new NpgsqlCommand(
            "SELECT set_config('app.contexto', @c, false), set_config('app.institucion_id', @i, false)", conexion);
        comando.Parameters.AddWithValue("c", contexto);
        comando.Parameters.AddWithValue("i", institucion?.ToString("D") ?? string.Empty);
        await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        return conexion;
    }

    private static async Task AfirmarPermisoDenegadoAsync(NpgsqlConnection conexion, string sql)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(conexion, sql));
        Assert.Equal(PermisoDenegado, error.SqlState);
    }

    private static async Task<int> EjecutarAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        return await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<long> EscalarAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        return (long)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    private static async Task<Guid> IdAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        return (Guid)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
