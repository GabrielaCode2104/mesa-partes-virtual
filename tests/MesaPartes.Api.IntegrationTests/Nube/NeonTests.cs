using System.Collections.Concurrent;
using System.Globalization;
using Hangfire;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.TareasEnSegundoPlano;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Nube;

/// <summary>Trabajo mínimo para comprobar que el servidor de Hangfire ejecuta trabajos contra Neon.</summary>
public static class TrabajoDeNube
{
    public static ConcurrentDictionary<Guid, DateTimeOffset> Ejecutados { get; } = new();

    public static void Ejecutar(Guid marca) => Ejecutados[marca] = DateTimeOffset.UtcNow;
}

/// <summary>
/// T040 (FR-033, RNF-13, principio II, R-23): verificación contra Neon, de la categoría <c>Cloud</c>. Se ejecuta a mano
/// (<c>dotnet test --solution MesaPartes.slnx --filter-trait "Categoria=Cloud"</c>) y se omite sola si no existen las
/// cadenas de T039 (el CI no las tiene). Comprueba con la conexión directa los roles, la migración, RLS, el interceptor y el
/// servidor de Hangfire, y que con la conexión del pooler (modo de transacción) las variables de sesión no son confiables.
/// </summary>
[Trait("Categoria", "Cloud")]
public sealed class NeonTests
{
    private const string Tabla = "nube_documentos";
    private const int ConexionesConcurrentes = 12;
    private const int IteracionesPorConexion = 20;

    private static readonly InterceptorDeConexion Interceptor = new();
    private static readonly SemaphoreSlim BloqueoDeMigracion = new(1, 1);
    private static bool _migrada;

    // ---------- Roles y conexión directa ----------

    [FactDeNube]
    public async Task Los_cuatro_roles_se_autentican_por_la_conexion_directa_y_ninguno_salta_RLS()
    {
        var roles = new Dictionary<string, string>
        {
            ["mpv_app"] = ConfiguracionDeNube.Aplicacion,
            ["mpv_cifrado"] = ConfiguracionDeNube.Cifrado,
            ["mpv_hangfire"] = ConfiguracionDeNube.Hangfire,
            ["mpv_migrador"] = ConfiguracionDeNube.Migrador,
        };

        foreach (var (rol, cadena) in roles)
        {
            Assert.DoesNotContain("-pooler", new NpgsqlConnectionStringBuilder(cadena).Host, StringComparison.Ordinal);

            await using var conexion = await AbrirAsync(cadena);
            Assert.Equal(rol, await EscalarAsync(conexion, "SELECT current_user"));
            Assert.Equal(
                "false",
                await EscalarAsync(conexion, "SELECT (rolsuper OR rolbypassrls)::text FROM pg_roles WHERE rolname = current_user"));
        }
    }

    // ---------- Migración ----------

    [FactDeNube]
    public async Task La_migracion_se_aplica_con_el_migrador_y_queda_con_RLS_y_la_funcion_de_subdominios()
    {
        await AsegurarMigracionAsync();

        await using var conexion = await AbrirAsync(ConfiguracionDeNube.Migrador);
        Assert.True(
            long.Parse(
                await EscalarAsync(
                    conexion,
                    "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace " +
                    "WHERE n.nspname = 'public' AND c.relkind = 'r' AND c.relrowsecurity AND c.relforcerowsecurity") ?? "0",
                CultureInfo.InvariantCulture) > 0,
            "Ninguna tabla de la migración tiene RLS habilitado y forzado.");
        Assert.Equal("1", await EscalarAsync(conexion, "SELECT count(*) FROM pg_proc WHERE proname = 'resolver_subdominio'"));

        // Repetirla no cambia nada: no quedan migraciones pendientes.
        using var contexto = AbrirContexto(new ContextoDeInstitucion(), ConfiguracionDeNube.Migrador, conInterceptor: false);
        Assert.Empty(await contexto.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken));
    }

    [FactDeNube]
    public async Task Tras_la_migracion_los_permisos_por_rol_son_los_de_roles_sql()
    {
        await AsegurarMigracionAsync();

        // La API y Hangfire no tocan la tabla de claves (P022); solo el servicio de cifrado la lee.
        await using (var aplicacion = await AbrirAsync(ConfiguracionDeNube.Aplicacion))
        {
            var denegado = await Assert.ThrowsAsync<PostgresException>(
                () => EscalarAsync(aplicacion, "SELECT count(*) FROM claves_institucion"));
            Assert.Equal("42501", denegado.SqlState);
        }

        await using (var cifrado = await AbrirAsync(ConfiguracionDeNube.Cifrado))
        {
            Assert.NotNull(await EscalarAsync(cifrado, "SELECT count(*) FROM claves_institucion"));
        }

        // Hangfire solo ve su esquema.
        await using var hangfire = await AbrirAsync(ConfiguracionDeNube.Hangfire);
        var sinAcceso = await Assert.ThrowsAsync<PostgresException>(
            () => EscalarAsync(hangfire, "SELECT count(*) FROM invitaciones"));
        Assert.Equal("42501", sinAcceso.SqlState);
    }

    // ---------- RLS e interceptor con la conexión directa ----------

    [FactDeNube]
    public async Task Con_RLS_cada_institucion_solo_ve_y_escribe_sus_filas_con_la_conexion_directa()
    {
        var institucionA = Guid.NewGuid();
        var institucionB = Guid.NewGuid();
        await PrepararTablaDePruebaAsync();
        try
        {
            using (var deA = AbrirContexto(ContextoDe(institucionA), ConfiguracionDeNube.Aplicacion))
            {
                await deA.Database.ExecuteSqlAsync(
                    $"INSERT INTO nube_documentos (institucion_id, titulo) VALUES ({institucionA}, 'de A')",
                    TestContext.Current.CancellationToken);
            }

            using (var deB = AbrirContexto(ContextoDe(institucionB), ConfiguracionDeNube.Aplicacion))
            {
                await deB.Database.ExecuteSqlAsync(
                    $"INSERT INTO nube_documentos (institucion_id, titulo) VALUES ({institucionB}, 'de B')",
                    TestContext.Current.CancellationToken);
            }

            using (var lecturaDeA = AbrirContexto(ContextoDe(institucionA), ConfiguracionDeNube.Aplicacion))
            {
                var titulos = await lecturaDeA.Database
                    .SqlQueryRaw<string>("SELECT titulo AS \"Value\" FROM nube_documentos")
                    .ToListAsync(TestContext.Current.CancellationToken);
                Assert.Equal(["de A"], titulos);

                // Escribir una fila de otra institución viola WITH CHECK.
                var cruzada = await Assert.ThrowsAsync<PostgresException>(() => lecturaDeA.Database.ExecuteSqlAsync(
                    $"INSERT INTO nube_documentos (institucion_id, titulo) VALUES ({institucionB}, 'cruzada')",
                    TestContext.Current.CancellationToken));
                Assert.Equal("42501", cruzada.SqlState);
            }

            // Sin institución fijada y en contexto de plataforma la base no devuelve filas.
            var plataforma = new ContextoDeInstitucion();
            plataforma.FijarPlataforma();
            foreach (var contexto in new[] { new ContextoDeInstitucion(), plataforma })
            {
                using var sinInstitucion = AbrirContexto(contexto, ConfiguracionDeNube.Aplicacion);
                var filas = await sinInstitucion.Database
                    .SqlQueryRaw<long>("SELECT count(*) AS \"Value\" FROM nube_documentos")
                    .SingleAsync(TestContext.Current.CancellationToken);
                Assert.Equal(0, filas);
            }
        }
        finally
        {
            await EliminarTablaDePruebaAsync();
        }
    }

    [FactDeNube]
    public async Task El_interceptor_fija_las_variables_de_sesion_y_no_las_filtra_entre_conexiones_de_la_directa()
    {
        var institucionA = Guid.NewGuid();
        var institucionB = Guid.NewGuid();

        using (var deA = AbrirContexto(ContextoDe(institucionA), ConfiguracionDeNube.Aplicacion))
        {
            Assert.Equal((institucionA.ToString("D"), "institucion"), await LeerVariablesAsync(deA));
        }

        // La conexión vuelve al grupo de Npgsql y la toma otra institución: ve la suya, nunca la anterior.
        using (var deB = AbrirContexto(ContextoDe(institucionB), ConfiguracionDeNube.Aplicacion))
        {
            Assert.Equal((institucionB.ToString("D"), "institucion"), await LeerVariablesAsync(deB));
        }

        using (var sinContexto = AbrirContexto(new ContextoDeInstitucion(), ConfiguracionDeNube.Aplicacion))
        {
            Assert.Equal((string.Empty, "ninguno"), await LeerVariablesAsync(sinContexto));
        }
    }

    // ---------- Hangfire ----------

    [FactDeNube]
    public async Task El_servidor_de_Hangfire_con_el_rol_de_Hangfire_ejecuta_un_trabajo_por_la_conexion_directa()
    {
        var servicios = new ServiceCollection();
        servicios.AddLogging(registro => registro.SetMinimumLevel(LogLevel.Warning));
        servicios.AgregarTareasEnSegundoPlano(ConfiguracionDeNube.Hangfire, iniciarServidor: true);

        await using var proveedor = servicios.BuildServiceProvider();
        var alojados = proveedor.GetServices<IHostedService>().ToList();
        foreach (var alojado in alojados)
        {
            await alojado.StartAsync(TestContext.Current.CancellationToken);
        }

        try
        {
            var marca = Guid.NewGuid();
            proveedor.GetRequiredService<IBackgroundJobClient>().Enqueue(() => TrabajoDeNube.Ejecutar(marca));

            await EsperarAsync(
                () => TrabajoDeNube.Ejecutados.ContainsKey(marca),
                TimeSpan.FromSeconds(90),
                "El servidor de Hangfire no ejecutó el trabajo en Neon.");
        }
        finally
        {
            foreach (var alojado in Enumerable.Reverse(alojados))
            {
                await alojado.StopAsync(CancellationToken.None);
            }
        }
    }

    // ---------- Pooler de Neon (modo de transacción) ----------

    [FactDeNube]
    public async Task Con_la_conexion_directa_las_variables_de_sesion_son_confiables()
    {
        var discrepancias = await ContarDiscrepanciasAsync(ConfiguracionDeNube.Aplicacion, enTransaccion: false);

        Assert.Equal(0, discrepancias);
    }

    [FactDeNube]
    public async Task Con_el_pooler_las_variables_de_sesion_no_son_confiables()
    {
        var discrepancias = await ContarDiscrepanciasAsync(ConfiguracionDeNube.PoolerAplicacion, enTransaccion: false);

        // Sin garantía de que la siguiente instrucción use la misma conexión del servidor, una variable de sesión puede
        // perderse o leerse de otro cliente: por eso la aplicación y Hangfire usan siempre la conexión directa (R-23).
        Assert.True(
            discrepancias > 0,
            $"El pooler conservó las variables de sesión en las {ConexionesConcurrentes * IteracionesPorConexion} lecturas; " +
            "revisar la conclusión de R-23.");
    }

    [FactDeNube]
    public async Task Con_el_pooler_SET_LOCAL_dentro_de_una_transaccion_si_es_confiable()
    {
        var discrepancias = await ContarDiscrepanciasAsync(ConfiguracionDeNube.PoolerAplicacion, enTransaccion: true);

        Assert.Equal(0, discrepancias);
    }

    // ---------- Apoyo ----------

    /// <summary>
    /// Varias conexiones (sin grupo de Npgsql) fijan una variable propia y la leen en una instrucción aparte; devuelve cuántas
    /// lecturas no coinciden con lo que la conexión había fijado. Con <paramref name="enTransaccion"/> la variable es local a
    /// la transacción (<c>set_config(..., true)</c>) y se lee dentro de ella.
    /// </summary>
    private static async Task<int> ContarDiscrepanciasAsync(string cadena, bool enTransaccion)
    {
        var cancelacion = TestContext.Current.CancellationToken;
        var sinGrupo = new NpgsqlConnectionStringBuilder(cadena) { Pooling = false }.ConnectionString;

        var tareas = Enumerable.Range(0, ConexionesConcurrentes).Select(_ => Task.Run(
            async () =>
            {
                var propia = Guid.NewGuid().ToString("D");
                await using var conexion = new NpgsqlConnection(sinGrupo);
                await conexion.OpenAsync(cancelacion);

                var discrepancias = 0;
                for (var i = 0; i < IteracionesPorConexion; i++)
                {
                    string leida;
                    if (enTransaccion)
                    {
                        await using var transaccion = await conexion.BeginTransactionAsync(cancelacion);
                        await FijarAsync(conexion, transaccion, propia, local: true, cancelacion);
                        leida = await LeerVariableAsync(conexion, transaccion, cancelacion);
                        await transaccion.CommitAsync(cancelacion);
                    }
                    else
                    {
                        await FijarAsync(conexion, null, propia, local: false, cancelacion);
                        leida = await LeerVariableAsync(conexion, null, cancelacion);
                    }

                    if (leida != propia)
                    {
                        discrepancias++;
                    }
                }

                return discrepancias;
            },
            cancelacion));

        return (await Task.WhenAll(tareas)).Sum();
    }

    private static async Task FijarAsync(
        NpgsqlConnection conexion, NpgsqlTransaction? transaccion, string valor, bool local, CancellationToken cancelacion)
    {
        await using var comando = new NpgsqlCommand("SELECT set_config('app.institucion_id', @valor, @local)", conexion, transaccion);
        comando.Parameters.AddWithValue("valor", valor);
        comando.Parameters.AddWithValue("local", local);
        await comando.ExecuteNonQueryAsync(cancelacion);
    }

    private static async Task<string> LeerVariableAsync(
        NpgsqlConnection conexion, NpgsqlTransaction? transaccion, CancellationToken cancelacion)
    {
        await using var comando = new NpgsqlCommand(
            "SELECT coalesce(current_setting('app.institucion_id', true), '')", conexion, transaccion);
        return (string)(await comando.ExecuteScalarAsync(cancelacion))!;
    }

    private static async Task AsegurarMigracionAsync()
    {
        await BloqueoDeMigracion.WaitAsync(TestContext.Current.CancellationToken);
        try
        {
            if (_migrada)
            {
                return;
            }

            using var contexto = AbrirContexto(new ContextoDeInstitucion(), ConfiguracionDeNube.Migrador, conInterceptor: false);
            await contexto.Database.MigrateAsync(TestContext.Current.CancellationToken);
            _migrada = true;
        }
        finally
        {
            BloqueoDeMigracion.Release();
        }
    }

    /// <summary>Crea con el migrador una tabla de prueba con la misma política de RLS que las tablas reales.</summary>
    private static async Task PrepararTablaDePruebaAsync()
    {
        await AsegurarMigracionAsync();
        await using var conexion = await AbrirAsync(ConfiguracionDeNube.Migrador);
        await EjecutarAsync(
            conexion,
            $"""
            DROP TABLE IF EXISTS {Tabla};
            CREATE TABLE {Tabla} (
                id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
                institucion_id uuid NOT NULL,
                titulo text NOT NULL);
            {AyudaRls.HabilitarSql(Tabla)}
            """);
    }

    private static async Task EliminarTablaDePruebaAsync()
    {
        await using var conexion = await AbrirAsync(ConfiguracionDeNube.Migrador);
        await EjecutarAsync(conexion, $"DROP TABLE IF EXISTS {Tabla}");
    }

    private static ContextoDeInstitucion ContextoDe(Guid institucion)
    {
        var contexto = new ContextoDeInstitucion();
        contexto.FijarInstitucion(institucion);
        return contexto;
    }

    private static MesaPartesDbContext AbrirContexto(ContextoDeInstitucion contexto, string cadena, bool conInterceptor = true)
    {
        var opciones = new DbContextOptionsBuilder<MesaPartesDbContext>().UseNpgsql(cadena);
        if (conInterceptor)
        {
            opciones.AddInterceptors(Interceptor);
        }

        return new MesaPartesDbContext(opciones.Options, contexto, new RelojSimulado());
    }

    /// <summary>Variables de sesión de RLS que ve la conexión del contexto: institución y contexto.</summary>
    private static async Task<(string Institucion, string Contexto)> LeerVariablesAsync(MesaPartesDbContext contexto)
    {
        var texto = await contexto.Database
            .SqlQueryRaw<string>(
                "SELECT coalesce(current_setting('app.institucion_id', true), '') || '|' || " +
                "coalesce(current_setting('app.contexto', true), '') AS \"Value\"")
            .SingleAsync(TestContext.Current.CancellationToken);
        var partes = texto.Split('|');
        return (partes[0], partes[1]);
    }

    private static async Task<NpgsqlConnection> AbrirAsync(string cadena)
    {
        var conexion = new NpgsqlConnection(cadena);
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        return conexion;
    }

    private static async Task<string?> EscalarAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        return Convert.ToString(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture);
    }

    private static async Task EjecutarAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static async Task EsperarAsync(Func<bool> condicion, TimeSpan limite, string mensaje)
    {
        var fin = DateTimeOffset.UtcNow + limite;
        while (DateTimeOffset.UtcNow < fin)
        {
            if (condicion())
            {
                return;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }

        Assert.Fail(mensaje);
    }
}
