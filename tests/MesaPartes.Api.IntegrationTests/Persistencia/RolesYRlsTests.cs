using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

/// <summary>
/// T031 con PostgreSQL real: roles de base de datos, política RLS de falla cerrada creada con <see cref="AyudaRls"/> y
/// variables de sesión establecidas por el interceptor de conexión. Las pruebas de aislamiento sobre las tablas reales
/// están en T029 (deben pasar con la migración de T038).
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class RolesYRlsTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private static readonly InterceptorDeConexion Interceptor = new();

    private readonly string _nombreBase = "t031_" + Guid.NewGuid().ToString("N");
    private readonly RelojSimulado _reloj = new();

    public async ValueTask InitializeAsync()
    {
        await postgres.CrearBaseConRolesAsync(_nombreBase, TestContext.Current.CancellationToken);

        // El migrador crea las tablas (queda como su dueño) y les habilita RLS con el asistente.
        using (var contexto = Abrir(new ContextoDeInstitucion(), RolDeBaseDeDatos.Migrador, conInterceptor: false))
        {
            await contexto.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        }

        await EjecutarAsync(RolDeBaseDeDatos.Migrador, AyudaRls.HabilitarSql("documentos"));
    }

    public async ValueTask DisposeAsync() => await postgres.EliminarBaseAsync(_nombreBase);

    // ---------- Roles ----------

    [Fact]
    public async Task Ningun_rol_es_superusuario_ni_puede_saltarse_RLS()
    {
        var atributos = await ContarAsync(
            RolDeBaseDeDatos.Propietario,
            "SELECT count(*) FROM pg_roles WHERE rolname IN ('mpv_migrador', 'mpv_app', 'mpv_hangfire', 'mpv_cifrado') " +
            "AND NOT rolsuper AND NOT rolbypassrls AND NOT rolcreatedb AND NOT rolcreaterole AND NOT rolreplication");

        Assert.Equal(4, atributos);
    }

    [Fact]
    public async Task El_script_de_roles_se_puede_ejecutar_otra_vez_sin_error()
    {
        await postgres.AplicarRolesAsync(_nombreBase, TestContext.Current.CancellationToken);
        await postgres.AplicarRolesAsync(_nombreBase, TestContext.Current.CancellationToken);

        Assert.Equal(4, await ContarAsync(
            RolDeBaseDeDatos.Propietario, "SELECT count(*) FROM pg_roles WHERE rolname LIKE 'mpv\\_%'"));
    }

    [Fact]
    public async Task El_migrador_es_dueno_de_las_tablas_y_la_aplicacion_no()
    {
        Assert.Equal(1, await ContarAsync(
            RolDeBaseDeDatos.Propietario,
            "SELECT count(*) FROM pg_tables WHERE tablename = 'documentos' AND tableowner = 'mpv_migrador'"));
    }

    [Theory]
    [InlineData("CREATE TABLE intruso (id int)")]
    [InlineData("DROP TABLE documentos")]
    [InlineData("ALTER TABLE documentos DISABLE ROW LEVEL SECURITY")]
    [InlineData("ALTER TABLE documentos NO FORCE ROW LEVEL SECURITY")]
    [InlineData("DROP POLICY aislamiento_por_institucion ON documentos")]
    [InlineData("TRUNCATE documentos")]
    public async Task La_aplicacion_no_puede_cambiar_la_estructura_ni_las_politicas(string sql)
    {
        var excepcion = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(RolDeBaseDeDatos.Aplicacion, sql));

        Assert.Equal("42501", excepcion.SqlState); // privilegios insuficientes
    }

    [Fact]
    public async Task Hangfire_no_ve_las_tablas_de_la_aplicacion_pero_si_su_esquema()
    {
        var excepcion = await Assert.ThrowsAsync<PostgresException>(
            () => ContarAsync(RolDeBaseDeDatos.Hangfire, "SELECT count(*) FROM documentos"));
        Assert.Equal("42501", excepcion.SqlState);

        await EjecutarAsync(RolDeBaseDeDatos.Hangfire, "CREATE TABLE hangfire.trabajo (id int)");
        Assert.Equal(0, await ContarAsync(RolDeBaseDeDatos.Hangfire, "SELECT count(*) FROM hangfire.trabajo"));
    }

    // ---------- RLS con el asistente ----------

    [Fact]
    public async Task El_asistente_habilita_y_fuerza_RLS_y_crea_la_politica()
    {
        Assert.Equal(1, await ContarAsync(
            RolDeBaseDeDatos.Propietario,
            "SELECT count(*) FROM pg_class WHERE relname = 'documentos' AND relrowsecurity AND relforcerowsecurity"));
        Assert.Equal(1, await ContarAsync(
            RolDeBaseDeDatos.Propietario,
            "SELECT count(*) FROM pg_policies WHERE tablename = 'documentos' AND policyname = 'aislamiento_por_institucion'"));

        // Ejecutarlo otra vez no falla ni duplica la política.
        await EjecutarAsync(RolDeBaseDeDatos.Migrador, AyudaRls.HabilitarSql("documentos"));
        Assert.Equal(1, await ContarAsync(
            RolDeBaseDeDatos.Propietario, "SELECT count(*) FROM pg_policies WHERE tablename = 'documentos'"));
    }

    [Fact]
    public async Task Con_RLS_cada_institucion_solo_ve_y_escribe_sus_filas_aun_con_SQL_directo()
    {
        var institucionA = Guid.NewGuid();
        var institucionB = Guid.NewGuid();
        await InsertarComoAplicacionAsync(institucionA, "rls de A");
        await InsertarComoAplicacionAsync(institucionB, "rls de B");

        // SQL directo del rol de aplicación, sin filtros de EF Core: la base de datos aísla por sí sola.
        using (var deA = Abrir(ContextoDe(institucionA), RolDeBaseDeDatos.Aplicacion))
        {
            var titulos = await deA.Database.SqlQueryRaw<string>(
                "SELECT titulo AS \"Value\" FROM documentos WHERE titulo LIKE 'rls de %'")
                .ToListAsync(TestContext.Current.CancellationToken);
            Assert.Equal(["rls de A"], titulos);

            // Escribir una fila de otra institución viola WITH CHECK.
            var intento = await Assert.ThrowsAsync<PostgresException>(() => deA.Database.ExecuteSqlAsync(
                $"INSERT INTO documentos (id, institucion_id, titulo, creado_en) VALUES (gen_random_uuid(), {institucionB}, 'cruzada', now())",
                TestContext.Current.CancellationToken));
            Assert.Equal("42501", intento.SqlState);
        }
    }

    [Fact]
    public async Task Sin_variable_o_en_contexto_de_plataforma_la_base_no_devuelve_filas()
    {
        await InsertarComoAplicacionAsync(Guid.NewGuid(), "visible solo para su institución");

        // Sin institución fijada: el interceptor deja el contexto en «ninguno».
        using (var sinContexto = Abrir(new ContextoDeInstitucion(), RolDeBaseDeDatos.Aplicacion))
        {
            Assert.Empty(await sinContexto.Database.SqlQueryRaw<string>("SELECT titulo AS \"Value\" FROM documentos")
                .ToListAsync(TestContext.Current.CancellationToken));
        }

        // Ámbito de plataforma: no lee tablas de institución.
        var plataforma = new ContextoDeInstitucion();
        plataforma.FijarPlataforma();
        using (var deLaPlataforma = Abrir(plataforma, RolDeBaseDeDatos.Aplicacion))
        {
            Assert.Empty(await deLaPlataforma.Database.SqlQueryRaw<string>("SELECT titulo AS \"Value\" FROM documentos")
                .ToListAsync(TestContext.Current.CancellationToken));
        }

        // Una conexión cualquiera del rol de aplicación, sin el interceptor, tampoco ve nada (variable ausente).
        Assert.Equal(0, await ContarAsync(RolDeBaseDeDatos.Aplicacion, "SELECT count(*) FROM documentos"));
    }

    [Fact]
    public async Task El_dueno_de_la_tabla_tambien_queda_sujeto_a_RLS_por_FORCE()
    {
        await InsertarComoAplicacionAsync(Guid.NewGuid(), "para el dueño");

        Assert.Equal(0, await ContarAsync(RolDeBaseDeDatos.Migrador, "SELECT count(*) FROM documentos"));
        Assert.True(await ContarAsync(RolDeBaseDeDatos.Propietario, "SELECT count(*) FROM documentos") >= 1); // superusuario
    }

    // ---------- Interceptor de conexión ----------

    [Fact]
    public async Task El_interceptor_establece_las_variables_de_sesion_con_parametros()
    {
        var institucion = Guid.NewGuid();

        using (var deInstitucion = Abrir(ContextoDe(institucion), RolDeBaseDeDatos.Aplicacion))
        {
            Assert.Equal(institucion.ToString("D"), await LeerAsync(deInstitucion, "app.institucion_id"));
            Assert.Equal("institucion", await LeerAsync(deInstitucion, "app.contexto"));
        }

        var plataforma = new ContextoDeInstitucion();
        plataforma.FijarPlataforma();
        using (var deLaPlataforma = Abrir(plataforma, RolDeBaseDeDatos.Aplicacion))
        {
            Assert.Equal(string.Empty, await LeerAsync(deLaPlataforma, "app.institucion_id"));
            Assert.Equal("plataforma", await LeerAsync(deLaPlataforma, "app.contexto"));
        }

        using (var sinContexto = Abrir(new ContextoDeInstitucion(), RolDeBaseDeDatos.Aplicacion))
        {
            Assert.Equal(string.Empty, await LeerAsync(sinContexto, "app.institucion_id"));
            Assert.Equal("ninguno", await LeerAsync(sinContexto, "app.contexto"));
        }
    }

    [Fact]
    public async Task No_Reset_On_Close_esta_prohibido()
    {
        var cadena = postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Aplicacion) + ";No Reset On Close=true";
        var opciones = new DbContextOptionsBuilder<ContextoDeFiltrosDePrueba>()
            .UseNpgsql(cadena).AddInterceptors(Interceptor).Options;
        using var contexto = new ContextoDeFiltrosDePrueba(opciones, ContextoDe(Guid.NewGuid()), _reloj);

        var excepcion = await Assert.ThrowsAsync<InvalidOperationException>(
            () => contexto.Database.ExecuteSqlRawAsync("SELECT 1", TestContext.Current.CancellationToken));

        Assert.Contains("No Reset On Close", excepcion.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Host=localhost;Database=x", false)]
    [InlineData("Host=localhost;Database=x;No Reset On Close=false", false)]
    [InlineData("Host=localhost;Database=x;No Reset On Close=true", true)]
    [InlineData("Host=localhost;Database=x;NoResetOnClose=true", true)]
    [InlineData("", false)]
    public void La_cadena_de_conexion_se_valida(string cadena, bool debeFallar)
    {
        if (debeFallar)
        {
            Assert.Throws<InvalidOperationException>(() => InterceptorDeConexion.ValidarCadenaDeConexion(cadena));
        }
        else
        {
            InterceptorDeConexion.ValidarCadenaDeConexion(cadena);
        }
    }

    // ---------- Asistente de RLS ----------

    [Theory]
    [InlineData("documentos")]
    [InlineData("claves_institucion")]
    [InlineData("_privada")]
    public void El_asistente_acepta_nombres_de_tabla_simples(string tabla)
    {
        var sql = AyudaRls.HabilitarSql(tabla);

        Assert.Contains($"ALTER TABLE \"{tabla}\" ENABLE ROW LEVEL SECURITY", sql, StringComparison.Ordinal);
        Assert.Contains($"ALTER TABLE \"{tabla}\" FORCE ROW LEVEL SECURITY", sql, StringComparison.Ordinal);
        Assert.Contains("WITH CHECK", sql, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("documentos; DROP TABLE usuarios")]
    [InlineData("Documentos")]
    [InlineData("con espacio")]
    [InlineData("\"comillas\"")]
    [InlineData("")]
    public void El_asistente_rechaza_nombres_que_no_son_identificadores_simples(string tabla)
    {
        Assert.ThrowsAny<ArgumentException>(() => AyudaRls.HabilitarSql(tabla));
        Assert.ThrowsAny<ArgumentException>(() => AyudaRls.DeshabilitarSql(tabla));
    }

    [Fact]
    public void La_condicion_exige_el_contexto_de_institucion_y_la_variable_de_sesion()
    {
        var condicion = AyudaRls.Condicion();

        Assert.Contains("current_setting('app.contexto', true) = 'institucion'", condicion, StringComparison.Ordinal);
        Assert.Contains("nullif(current_setting('app.institucion_id', true), '')::uuid", condicion, StringComparison.Ordinal);
    }

    // ---------- Apoyo ----------

    private static ContextoDeInstitucion ContextoDe(Guid institucion)
    {
        var contexto = new ContextoDeInstitucion();
        contexto.FijarInstitucion(institucion);
        return contexto;
    }

    private ContextoDeFiltrosDePrueba Abrir(ContextoDeInstitucion contexto, RolDeBaseDeDatos rol, bool conInterceptor = true)
    {
        var opciones = new DbContextOptionsBuilder<ContextoDeFiltrosDePrueba>()
            .UseNpgsql(postgres.CadenaDeConexionPara(_nombreBase, rol));
        if (conInterceptor)
        {
            opciones.AddInterceptors(Interceptor);
        }

        return new ContextoDeFiltrosDePrueba(opciones.Options, contexto, _reloj);
    }

    private async Task InsertarComoAplicacionAsync(Guid institucion, string titulo)
    {
        using var contexto = Abrir(ContextoDe(institucion), RolDeBaseDeDatos.Aplicacion);
        contexto.Documentos.Add(new DocumentoDePrueba { InstitucionId = institucion, Titulo = titulo });
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<string> LeerAsync(ContextoDeFiltrosDePrueba contexto, string variable)
        => (await contexto.Database.SqlQuery<string>($"SELECT current_setting({variable}, true) AS \"Value\"")
            .ToListAsync(TestContext.Current.CancellationToken)).Single();

    private async Task EjecutarAsync(RolDeBaseDeDatos rol, string sql)
    {
        await using var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(_nombreBase, rol));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using var comando = new NpgsqlCommand(sql, conexion);
        await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private async Task<long> ContarAsync(RolDeBaseDeDatos rol, string sql)
    {
        await using var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(_nombreBase, rol));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using var comando = new NpgsqlCommand(sql, conexion);
        return (long)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
