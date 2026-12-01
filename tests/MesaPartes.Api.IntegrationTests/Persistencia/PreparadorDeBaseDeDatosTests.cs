using System.Security.Cryptography;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Testcontainers.PostgreSql;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

/// <summary>
/// PostgreSQL 18 propio de estas pruebas: el comando de preparación crea los roles del clúster y cambia sus contraseñas, así
/// que no puede compartir contenedor con el accesorio general. Hace de PostgreSQL de Aspire: la base se llama
/// <c>mesapartes</c> y el usuario de administración es el superusuario <c>postgres</c>.
/// </summary>
public sealed class ContenedorParaPreparar : IAsyncLifetime
{
    private readonly PostgreSqlContainer _contenedor = new PostgreSqlBuilder("postgres:18").WithDatabase("mesapartes").Build();

    public string CadenaDeAdministracion => _contenedor.GetConnectionString();

    public ValueTask InitializeAsync() => new(_contenedor.StartAsync());

    public async ValueTask DisposeAsync() => await _contenedor.DisposeAsync();
}

/// <summary>
/// T142 (R-02, R-14, principio II): tras <see cref="PreparadorDeBaseDeDatos"/> la base queda como la deja T031/T038/T039 en
/// Neon, y con las cadenas que el AppHost inyecta a la API ésta se conecta como <c>mpv_app</c>: no es superusuario, no se
/// salta RLS y no puede cambiar la estructura. El comando es idempotente y vuelve a asignar las contraseñas configuradas.
/// </summary>
public sealed class PreparadorDeBaseDeDatosTests(ContenedorParaPreparar contenedor) : IClassFixture<ContenedorParaPreparar>
{
    private static ContrasenasDeLosRoles ContrasenasNuevas()
        => new(Nueva(), Nueva(), Nueva(), Nueva());

    private static string Nueva() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    private async Task<NpgsqlConnection> AbrirAsync(string usuario, string contrasena)
    {
        var cadena = new NpgsqlConnectionStringBuilder(contenedor.CadenaDeAdministracion)
        {
            Username = usuario,
            Password = contrasena,
            Pooling = false,
        };
        var conexion = new NpgsqlConnection(cadena.ConnectionString);
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        return conexion;
    }

    private static async Task<string?> EscalarAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        return Convert.ToString(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task EjecutarAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    // ---------- La API nunca es superusuario ----------

    [Fact]
    public async Task Con_las_cadenas_de_la_API_la_conexion_es_mpv_app_sin_ser_superusuario_ni_saltarse_RLS()
    {
        var contrasenas = ContrasenasNuevas();
        await PreparadorDeBaseDeDatos.PrepararAsync(contenedor.CadenaDeAdministracion, contrasenas, TestContext.Current.CancellationToken);
        var institucion = Guid.NewGuid();

        // El administrador siembra una fila en una tabla con RLS, sin disparar claves foráneas.
        await using (var admin = new NpgsqlConnection(contenedor.CadenaDeAdministracion))
        {
            await admin.OpenAsync(TestContext.Current.CancellationToken);
            await EjecutarAsync(
                admin,
                $"""
                SET session_replication_role = replica;
                INSERT INTO invitaciones
                    (id, institucion_id, nombres, correo, correo_idx, rol, token_hash, expira_en, creada_por)
                VALUES
                    (gen_random_uuid(), '{institucion}', '\x00'::bytea, '\x00'::bytea, 'indice', 'administrador_institucion',
                     gen_random_uuid()::text, now() + interval '72 hours', gen_random_uuid());
                """);
            Assert.Equal("true", await EscalarAsync(admin, "SELECT rolsuper::text FROM pg_roles WHERE rolname = current_user"));
        }

        await using var aplicacion = await AbrirAsync("mpv_app", contrasenas.Aplicacion);

        Assert.Equal("mpv_app", await EscalarAsync(aplicacion, "SELECT current_user"));
        Assert.Equal(
            "false",
            await EscalarAsync(
                aplicacion,
                "SELECT (rolsuper OR rolbypassrls OR rolcreaterole OR rolcreatedb OR rolreplication)::text FROM pg_roles WHERE rolname = current_user"));

        // RLS se aplica: sin variable de sesión la base no devuelve la fila que sí existe...
        Assert.Equal("0", await EscalarAsync(aplicacion, "SELECT count(*) FROM invitaciones"));

        // ...y con la variable de su institución, sí.
        await using (var fijar = new NpgsqlCommand(
            "SELECT set_config('app.institucion_id', @institucion, false), set_config('app.contexto', 'institucion', false)", aplicacion))
        {
            fijar.Parameters.AddWithValue("institucion", institucion.ToString("D"));
            await fijar.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal("1", await EscalarAsync(aplicacion, "SELECT count(*) FROM invitaciones"));

        // Tampoco puede cambiar la estructura ni las políticas.
        var intento = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(aplicacion, "CREATE TABLE intruso (id int)"));
        Assert.Equal("42501", intento.SqlState);
        intento = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(aplicacion, "ALTER TABLE invitaciones DISABLE ROW LEVEL SECURITY"));
        Assert.Equal("42501", intento.SqlState);
    }

    [Fact]
    public async Task Los_cuatro_roles_quedan_con_su_contrasena_su_dominio_y_sus_permisos()
    {
        var contrasenas = ContrasenasNuevas();
        await PreparadorDeBaseDeDatos.PrepararAsync(contenedor.CadenaDeAdministracion, contrasenas, TestContext.Current.CancellationToken);

        foreach (var (rol, contrasena) in contrasenas.Pares)
        {
            await using var conexion = await AbrirAsync(rol, contrasena);
            Assert.Equal(rol, await EscalarAsync(conexion, "SELECT current_user"));
            Assert.Equal("false", await EscalarAsync(conexion, "SELECT (rolsuper OR rolbypassrls)::text FROM pg_roles WHERE rolname = current_user"));
        }

        await using var migrador = await AbrirAsync("mpv_migrador", contrasenas.Migrador);
        Assert.Equal("0", await EscalarAsync(migrador, "SELECT count(*) FROM pg_tables WHERE schemaname = 'public' AND tableowner <> 'mpv_migrador'"));
        Assert.Equal("mpv_hangfire", await EscalarAsync(migrador, "SELECT nspowner::regrole::text FROM pg_namespace WHERE nspname = 'hangfire'"));

        // Las claves de las instituciones solo las lee el servicio de cifrado (P022).
        await using var cifrado = await AbrirAsync("mpv_cifrado", contrasenas.Cifrado);
        Assert.Equal("0", await EscalarAsync(cifrado, "SELECT count(*) FROM claves_institucion"));
        await using var aplicacion = await AbrirAsync("mpv_app", contrasenas.Aplicacion);
        var denegado = await Assert.ThrowsAsync<PostgresException>(() => EscalarAsync(aplicacion, "SELECT count(*) FROM claves_institucion"));
        Assert.Equal("42501", denegado.SqlState);
    }

    // ---------- Idempotencia y contraseñas ----------

    [Fact]
    public async Task Repetir_la_preparacion_no_falla_y_vuelve_a_asignar_las_contrasenas()
    {
        var primeras = ContrasenasNuevas();
        await PreparadorDeBaseDeDatos.PrepararAsync(contenedor.CadenaDeAdministracion, primeras, TestContext.Current.CancellationToken);
        var segundas = ContrasenasNuevas();

        await PreparadorDeBaseDeDatos.PrepararAsync(contenedor.CadenaDeAdministracion, segundas, TestContext.Current.CancellationToken);

        var rechazada = await Assert.ThrowsAsync<PostgresException>(() => AbrirAsync("mpv_app", primeras.Aplicacion));
        Assert.Equal("28P01", rechazada.SqlState); // autenticación fallida
        await using var conexion = await AbrirAsync("mpv_app", segundas.Aplicacion);
        Assert.Equal("mpv_app", await EscalarAsync(conexion, "SELECT current_user"));
    }

    [Fact]
    public async Task Una_contrasena_con_comillas_se_asigna_tal_cual()
    {
        var conComillas = new ContrasenasDeLosRoles(Nueva(), "con'comilla\"y;punto$$dolar" + Nueva(), Nueva(), Nueva());

        await PreparadorDeBaseDeDatos.PrepararAsync(contenedor.CadenaDeAdministracion, conComillas, TestContext.Current.CancellationToken);

        await using var conexion = await AbrirAsync("mpv_app", conComillas.Aplicacion);
        Assert.Equal("mpv_app", await EscalarAsync(conexion, "SELECT current_user"));
    }

    // ---------- El comando ----------

    [Fact]
    public async Task El_comando_prepara_la_base_con_la_configuracion_del_AppHost_sin_mostrar_las_contrasenas()
    {
        var contrasenas = ContrasenasNuevas();
        var configuracion = Configuracion(contenedor.CadenaDeAdministracion, contrasenas);
        using var salida = new StringWriter();
        using var error = new StringWriter();

        var codigo = await PreparadorDeBaseDeDatos.EjecutarAsync(configuracion, salida, error, TestContext.Current.CancellationToken);

        Assert.Equal(0, codigo);
        Assert.Empty(error.ToString());
        Assert.Contains("Base de datos preparada", salida.ToString(), StringComparison.Ordinal);
        foreach (var (_, contrasena) in contrasenas.Pares)
        {
            Assert.DoesNotContain(contrasena, salida.ToString(), StringComparison.Ordinal);
        }

        await using var conexion = await AbrirAsync("mpv_app", contrasenas.Aplicacion);
        Assert.Equal("mpv_app", await EscalarAsync(conexion, "SELECT current_user"));
    }

    [Fact]
    public async Task Si_no_se_puede_conectar_el_comando_falla_con_1_y_sin_mostrar_las_contrasenas()
    {
        var contrasenas = ContrasenasNuevas();
        var inalcanzable = "Host=127.0.0.1;Port=1;Database=mesapartes;Username=postgres;Password=" + Nueva() + ";Timeout=3";
        using var salida = new StringWriter();
        using var error = new StringWriter();

        var codigo = await PreparadorDeBaseDeDatos.EjecutarAsync(
            Configuracion(inalcanzable, contrasenas), salida, error, TestContext.Current.CancellationToken);

        Assert.Equal(1, codigo);
        Assert.Empty(salida.ToString());
        Assert.Contains("No se pudo preparar la base de datos", error.ToString(), StringComparison.Ordinal);
        foreach (var (_, contrasena) in contrasenas.Pares)
        {
            Assert.DoesNotContain(contrasena, error.ToString(), StringComparison.Ordinal);
        }
    }

    private static IConfiguration Configuracion(string administracion, ContrasenasDeLosRoles contrasenas)
        => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [PreparadorDeBaseDeDatos.ConfiguracionDeLaCadenaDeAdministracion] = administracion,
            ["BaseDeDatos:ContrasenaMigrador"] = contrasenas.Migrador,
            ["BaseDeDatos:ContrasenaAplicacion"] = contrasenas.Aplicacion,
            ["BaseDeDatos:ContrasenaHangfire"] = contrasenas.Hangfire,
            ["BaseDeDatos:ContrasenaCifrado"] = contrasenas.Cifrado,
        }).Build();
}
