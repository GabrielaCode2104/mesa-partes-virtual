using MesaPartes.Api.IntegrationTests.Soporte;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Aislamiento;

/// <summary>
/// T080 (FR-001, FR-026, RNF-13): el contexto de plataforma (superadministrador) con el rol <c>mpv_app</c>, nunca con el
/// superusuario: lee todas las instituciones pero ninguna tabla de institución, y solo puede invitar al primer administrador por la
/// función <c>SECURITY DEFINER</c> <c>invitar_primer_administrador</c>. Las políticas de <c>instituciones</c> y la función las crea
/// la migración de T080.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class ContextoPlataformaTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string LlamadaALaFuncion =
        "SELECT invitar_primer_administrador(@id, @inst, @creador, '\\x0a0b'::bytea, '\\x0c0d'::bytea, 'indice-correo', @hash, now() + interval '72 hours', now())";

    private readonly string _nombreBase = "t080_" + Guid.NewGuid().ToString("N");
    private readonly Guid _a = Guid.CreateVersion7();
    private readonly Guid _b = Guid.CreateVersion7();
    private readonly Guid _superadministrador = Guid.CreateVersion7();
    private readonly Guid _usuarioDeA = Guid.CreateVersion7();

    public async ValueTask InitializeAsync()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        await EsquemaInicial.PrepararAsync(postgres, _nombreBase, cancelacion);
        await postgres.EjecutarEnBaseAsync(_nombreBase, $"""
            INSERT INTO instituciones (id, nombre, tipo, subdominio, estado, color_institucional, creada_en, actualizada_en)
            VALUES ('{_a}', 'Colegio A', 'privada', 'cole-a', 'activa', '#1F3A5F', now(), now()),
                   ('{_b}', 'Colegio B', 'publica', 'cole-b', 'activa', '#1F3A5F', now(), now());
            INSERT INTO usuarios (id, institucion_id, dni_idx, correo_idx, dni, nombres, correo, celular, correo_verificado,
                celular_verificado, segundo_factor_activo, intentos_fallidos, estado, es_superadministrador, creado_en)
            VALUES ('{_superadministrador}', NULL, 'dni-super', 'c-super', '\x01', '\x02', '\x03', '\x04', true, false, true, 0, 'activo', true, now()),
                   ('{_usuarioDeA}', '{_a}', 'dni-a', 'c-a', '\x01', '\x02', '\x03', '\x04', true, true, true, 0, 'activo', false, now());
            """, cancelacion);
        await EsquemaInicial.SembrarInvitacionAsync(postgres, _nombreBase, _a, cancelacion);
    }

    public async ValueTask DisposeAsync() => await postgres.EliminarBaseAsync(_nombreBase);

    // ---------- políticas de instituciones ----------

    [Fact]
    public async Task La_tabla_instituciones_tiene_RLS_habilitado_y_sus_politicas()
    {
        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Propietario);

        Assert.Equal(1, await EscalarAsync(conexion, "SELECT count(*) FROM pg_class WHERE relname = 'instituciones' AND relkind = 'r' AND relrowsecurity"));
        Assert.Equal(2, await EscalarAsync(conexion, "SELECT count(*) FROM pg_policies WHERE tablename = 'instituciones'"));
    }

    [Fact]
    public async Task El_contexto_de_plataforma_lee_todas_las_instituciones()
    {
        await using var conexion = await AbrirComoAplicacionAsync("plataforma", null);

        Assert.Equal(2, await EscalarAsync(conexion, "SELECT count(*) FROM instituciones"));
    }

    [Fact]
    public async Task El_contexto_de_institucion_lee_solo_su_propia_fila()
    {
        await using var conexion = await AbrirComoAplicacionAsync("institucion", _a);

        Assert.Equal(1, await EscalarAsync(conexion, "SELECT count(*) FROM instituciones"));
        Assert.Equal(1, await EscalarAsync(conexion, "SELECT count(*) FROM instituciones WHERE id = @a", ("a", _a)));
        Assert.Equal(0, await EscalarAsync(conexion, "SELECT count(*) FROM instituciones WHERE id = @b", ("b", _b)));
    }

    [Theory]
    [InlineData("ninguno")]
    [InlineData("")]
    public async Task Sin_contexto_o_con_contexto_ninguno_no_se_ve_ninguna_institucion(string contexto)
    {
        await using var conexion = await AbrirComoAplicacionAsync(contexto, null);

        Assert.Equal(0, await EscalarAsync(conexion, "SELECT count(*) FROM instituciones"));
    }

    [Fact]
    public async Task El_contexto_de_plataforma_puede_registrar_y_modificar_instituciones()
    {
        await using var conexion = await AbrirComoAplicacionAsync("plataforma", null);

        Assert.Equal(1, await EjecutarAsync(conexion, """
            INSERT INTO instituciones (id, nombre, tipo, subdominio, estado, color_institucional, creada_en, actualizada_en)
            VALUES (gen_random_uuid(), 'Colegio C', 'privada', 'cole-c', 'activa', '#1F3A5F', now(), now())
            """));
        Assert.Equal(1, await EjecutarAsync(conexion, "UPDATE instituciones SET estado = 'desactivada' WHERE id = @a", ("a", _a)));
    }

    [Fact]
    public async Task Una_institucion_no_puede_insertar_modificar_ni_borrar_instituciones()
    {
        await using var conexion = await AbrirComoAplicacionAsync("institucion", _a);

        var insertar = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(conexion, """
            INSERT INTO instituciones (id, nombre, tipo, subdominio, estado, color_institucional, creada_en, actualizada_en)
            VALUES (gen_random_uuid(), 'Colegio C', 'privada', 'cole-c', 'activa', '#1F3A5F', now(), now())
            """));
        Assert.Equal("42501", insertar.SqlState);
        Assert.Equal(0, await EjecutarAsync(conexion, "UPDATE instituciones SET nombre = 'Otro nombre' WHERE id = @a", ("a", _a)));
        Assert.Equal(0, await EjecutarAsync(conexion, "DELETE FROM instituciones WHERE id = @a", ("a", _a)));
        Assert.Equal(2, await ContarComoPropietarioAsync("SELECT count(*) FROM instituciones"));
    }

    [Fact]
    public async Task La_resolucion_de_subdominio_sigue_funcionando_sin_contexto_con_RLS_activo()
    {
        await using var conexion = await AbrirComoAplicacionAsync("ninguno", null);

        Assert.Equal(1, await EscalarAsync(conexion, "SELECT count(*) FROM resolver_subdominio('COLE-A')"));
        Assert.Equal(0, await EscalarAsync(conexion, "SELECT count(*) FROM resolver_subdominio('no-existe')"));
    }

    // ---------- el superadministrador no lee tablas de institución ----------

    [Theory]
    [InlineData("invitaciones")]
    [InlineData("sesiones")]
    [InlineData("codigos_verificacion")]
    [InlineData("mensajes_salientes")]
    [InlineData("tokens_usuario")]
    public async Task El_contexto_de_plataforma_no_lee_las_tablas_de_institucion(string tabla)
    {
        await using var conexion = await AbrirComoAplicacionAsync("plataforma", null);

        Assert.Equal(0, await EscalarAsync(conexion, $"SELECT count(*) FROM {tabla}"));
    }

    [Fact]
    public async Task El_contexto_de_plataforma_no_lee_a_los_usuarios_de_una_institucion_solo_a_los_superadministradores()
    {
        await using var conexion = await AbrirComoAplicacionAsync("plataforma", null);

        Assert.Equal(0, await EscalarAsync(conexion, "SELECT count(*) FROM usuarios WHERE institucion_id IS NOT NULL"));
        Assert.Equal(1, await EscalarAsync(conexion, "SELECT count(*) FROM usuarios WHERE es_superadministrador"));
    }

    [Fact]
    public async Task El_contexto_de_plataforma_no_puede_insertar_directamente_invitaciones_de_una_institucion()
    {
        await using var conexion = await AbrirComoAplicacionAsync("plataforma", null);

        var intento = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(conexion, """
            INSERT INTO invitaciones (id, institucion_id, nombres, correo, correo_idx, rol, token_hash, expira_en, creada_por)
            VALUES (gen_random_uuid(), @a, '\x00'::bytea, '\x00'::bytea, 'i', 'administrador_institucion', gen_random_uuid()::text, now(), @c)
            """, ("a", _b), ("c", _superadministrador)));

        Assert.Equal("42501", intento.SqlState);
    }

    // ---------- invitar_primer_administrador ----------

    [Fact]
    public async Task La_funcion_es_SECURITY_DEFINER_con_ruta_de_busqueda_fija_y_solo_la_ejecuta_la_aplicacion()
    {
        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Propietario);

        Assert.Equal(1, await EscalarAsync(conexion,
            "SELECT count(*) FROM pg_proc WHERE proname = 'invitar_primer_administrador' AND prosecdef " +
            "AND EXISTS (SELECT 1 FROM unnest(proconfig) c WHERE c LIKE 'search_path=%')"));
        Assert.Equal(1, await EscalarAsync(conexion, "SELECT count(*) FROM information_schema.routine_privileges WHERE routine_name = 'invitar_primer_administrador' AND grantee = 'mpv_app'"));
        Assert.Equal(0, await EscalarAsync(conexion, "SELECT count(*) FROM information_schema.routine_privileges WHERE routine_name = 'invitar_primer_administrador' AND grantee NOT IN ('mpv_app', 'mpv_migrador', 'postgres')"));
    }

    [Fact]
    public async Task El_superadministrador_invita_al_primer_administrador_sin_poder_leer_la_invitacion()
    {
        await using var plataforma = await AbrirComoAplicacionAsync("plataforma", null);
        var invitacion = Guid.CreateVersion7();

        await EjecutarAsync(plataforma, LlamadaALaFuncion, ("id", invitacion), ("inst", _b), ("creador", _superadministrador), ("hash", "hash-de-prueba-1"));

        // La invitación existe, es de la institución indicada y es para el rol de administrador...
        Assert.Equal(1, await ContarComoPropietarioAsync(
            $"SELECT count(*) FROM invitaciones WHERE id = '{invitacion}' AND institucion_id = '{_b}' AND rol = 'administrador_institucion' " +
            $"AND token_hash = 'hash-de-prueba-1' AND creada_por = '{_superadministrador}' AND usada_en IS NULL"));
        // ...pero el contexto de plataforma no la ve, y la institución sí.
        Assert.Equal(0, await EscalarAsync(plataforma, "SELECT count(*) FROM invitaciones"));
        await using var institucion = await AbrirComoAplicacionAsync("institucion", _b);
        Assert.Equal(1, await EscalarAsync(institucion, "SELECT count(*) FROM invitaciones WHERE id = @i", ("i", invitacion)));
    }

    // ---------- reenvío (T143) ----------

    [Fact]
    public async Task Invitar_otra_vez_invalida_la_invitacion_anterior_sin_usar_de_esa_institucion_y_solo_de_ella()
    {
        // Sembradas: una invitación de administrador sin usar en A (la de EsquemaInicial) y una de otro rol y otra de B.
        await postgres.EjecutarEnBaseAsync(_nombreBase, $"""
            SET session_replication_role = replica;
            INSERT INTO invitaciones (id, institucion_id, nombres, correo, correo_idx, rol, token_hash, expira_en, creada_por)
            VALUES (gen_random_uuid(), '{_a}', '\x00', '\x00', 'i', 'mesa_partes', 'hash-de-personal', now() + interval '72 hours', '{_superadministrador}'),
                   (gen_random_uuid(), '{_b}', '\x00', '\x00', 'i', 'administrador_institucion', 'hash-de-b', now() + interval '72 hours', '{_superadministrador}');
            """, TestContext.Current.CancellationToken);
        await using var plataforma = await AbrirComoAplicacionAsync("plataforma", null);

        await EjecutarAsync(plataforma, LlamadaALaFuncion, ("id", Guid.CreateVersion7()), ("inst", _a), ("creador", _superadministrador), ("hash", "hash-nuevo-de-a"));

        Assert.Equal(1, await ContarComoPropietarioAsync(
            $"SELECT count(*) FROM invitaciones WHERE institucion_id = '{_a}' AND rol = 'administrador_institucion' AND usada_en IS NULL AND expira_en > now()"));
        Assert.Equal(1, await ContarComoPropietarioAsync("SELECT count(*) FROM invitaciones WHERE token_hash = 'hash-nuevo-de-a' AND expira_en > now()"));
        Assert.Equal(1, await ContarComoPropietarioAsync("SELECT count(*) FROM invitaciones WHERE token_hash = 'hash-de-personal' AND expira_en > now()"));
        Assert.Equal(1, await ContarComoPropietarioAsync("SELECT count(*) FROM invitaciones WHERE token_hash = 'hash-de-b' AND expira_en > now()"));
    }

    [Fact]
    public async Task Invitar_a_una_institucion_que_ya_tiene_un_administrador_se_rechaza_y_no_cambia_nada()
    {
        await postgres.EjecutarEnBaseAsync(_nombreBase, $"UPDATE invitaciones SET usada_en = now() WHERE institucion_id = '{_a}'", TestContext.Current.CancellationToken);
        await using var plataforma = await AbrirComoAplicacionAsync("plataforma", null);

        var intento = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            plataforma, LlamadaALaFuncion, ("id", Guid.CreateVersion7()), ("inst", _a), ("creador", _superadministrador), ("hash", "hash-rechazado")));

        Assert.Contains("administrador_existente", intento.MessageText, StringComparison.Ordinal);
        Assert.Equal(0, await ContarComoPropietarioAsync("SELECT count(*) FROM invitaciones WHERE token_hash = 'hash-rechazado'"));
        Assert.Equal("plataforma", await TextoAsync(plataforma, "SELECT current_setting('app.contexto', true)"));
    }

    [Fact]
    public async Task La_funcion_restaura_el_contexto_de_plataforma_al_terminar()
    {
        await using var plataforma = await AbrirComoAplicacionAsync("plataforma", null);

        await EjecutarAsync(plataforma, LlamadaALaFuncion, ("id", Guid.CreateVersion7()), ("inst", _b), ("creador", _superadministrador), ("hash", "hash-de-prueba-2"));

        Assert.Equal("plataforma", await TextoAsync(plataforma, "SELECT current_setting('app.contexto', true)"));
        Assert.Equal(string.Empty, await TextoAsync(plataforma, "SELECT coalesce(current_setting('app.institucion_id', true), '')"));
        Assert.Equal(0, await EscalarAsync(plataforma, "SELECT count(*) FROM invitaciones"));
    }

    [Fact]
    public async Task La_funcion_restaura_el_contexto_aunque_la_insercion_falle_dentro_de_una_transaccion()
    {
        await using var plataforma = await AbrirComoAplicacionAsync("plataforma", null);
        await using var transaccion = await plataforma.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await EjecutarAsync(plataforma, LlamadaALaFuncion, ("id", Guid.CreateVersion7()), ("inst", _b), ("creador", _superadministrador), ("hash", "hash-repetido"));

        // Un segundo intento con el mismo token viola la unicidad: el error sube tal cual.
        var repetido = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            plataforma, LlamadaALaFuncion, ("id", Guid.CreateVersion7()), ("inst", _b), ("creador", _superadministrador), ("hash", "hash-repetido")));

        Assert.Equal("23505", repetido.SqlState);
        await transaccion.RollbackAsync(TestContext.Current.CancellationToken);
        Assert.Equal("plataforma", await TextoAsync(plataforma, "SELECT current_setting('app.contexto', true)"));
    }

    [Theory]
    [InlineData("institucion")]
    [InlineData("ninguno")]
    public async Task La_funcion_solo_se_puede_usar_desde_el_contexto_de_plataforma(string contexto)
    {
        await using var conexion = await AbrirComoAplicacionAsync(contexto, contexto == "institucion" ? _a : null);

        var intento = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            conexion, LlamadaALaFuncion, ("id", Guid.CreateVersion7()), ("inst", _b), ("creador", _superadministrador), ("hash", "hash-de-prueba-3")));

        Assert.Equal("42501", intento.SqlState);
        Assert.Equal(0, await ContarComoPropietarioAsync("SELECT count(*) FROM invitaciones WHERE token_hash = 'hash-de-prueba-3'"));
    }

    [Fact]
    public async Task La_funcion_exige_que_quien_invita_sea_un_superadministrador_activo()
    {
        await using var plataforma = await AbrirComoAplicacionAsync("plataforma", null);

        var noSuperadministrador = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            plataforma, LlamadaALaFuncion, ("id", Guid.CreateVersion7()), ("inst", _b), ("creador", _usuarioDeA), ("hash", "hash-de-prueba-4")));
        var inexistente = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            plataforma, LlamadaALaFuncion, ("id", Guid.CreateVersion7()), ("inst", _b), ("creador", Guid.CreateVersion7()), ("hash", "hash-de-prueba-5")));

        Assert.Contains("creador_no_autorizado", noSuperadministrador.MessageText, StringComparison.Ordinal);
        Assert.Contains("creador_no_autorizado", inexistente.MessageText, StringComparison.Ordinal);
        Assert.Equal(0, await ContarComoPropietarioAsync("SELECT count(*) FROM invitaciones WHERE token_hash LIKE 'hash-de-prueba-%'"));
    }

    [Fact]
    public async Task La_funcion_rechaza_una_institucion_inexistente()
    {
        await using var plataforma = await AbrirComoAplicacionAsync("plataforma", null);

        var intento = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            plataforma, LlamadaALaFuncion, ("id", Guid.CreateVersion7()), ("inst", Guid.CreateVersion7()), ("creador", _superadministrador), ("hash", "hash-de-prueba-6")));

        Assert.Contains("institucion_inexistente", intento.MessageText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(RolDeBaseDeDatos.Hangfire)]
    [InlineData(RolDeBaseDeDatos.Cifrado)]
    public async Task Otros_roles_de_base_de_datos_no_pueden_ejecutar_la_funcion(RolDeBaseDeDatos rol)
    {
        await using var conexion = await AbrirAsync(rol);

        var intento = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            conexion, LlamadaALaFuncion, ("id", Guid.CreateVersion7()), ("inst", _b), ("creador", _superadministrador), ("hash", "hash-de-prueba-7")));

        Assert.Equal("42501", intento.SqlState);
    }

    // ---------- apoyo ----------

    private async Task<NpgsqlConnection> AbrirAsync(RolDeBaseDeDatos rol)
    {
        var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(_nombreBase, rol));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        return conexion;
    }

    private async Task<NpgsqlConnection> AbrirComoAplicacionAsync(string contexto, Guid? institucion)
    {
        var conexion = await AbrirAsync(RolDeBaseDeDatos.Aplicacion);
        await EjecutarAsync(
            conexion,
            "SELECT set_config('app.contexto', @c, false), set_config('app.institucion_id', @i, false)",
            ("c", contexto), ("i", institucion?.ToString("D") ?? string.Empty));
        return conexion;
    }

    private async Task<long> ContarComoPropietarioAsync(string sql)
    {
        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Propietario);
        return await EscalarAsync(conexion, sql);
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

    private static async Task<string> TextoAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = Crear(conexion, sql, []);
        return (string)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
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
