using DotNet.Testcontainers.Containers;
using MesaPartes.Api.IntegrationTests.Soporte;
using Testcontainers.PostgreSql;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

/// <summary>
/// Contenedor propio de PostgreSQL 18 con un propietario de base que no es superusuario, como en Neon: puede crear roles
/// pero no cambiar atributos como <c>SUPERUSER</c> ni <c>BYPASSRLS</c>. Es aparte del accesorio compartido porque los roles
/// <c>mpv_*</c> son del clúster y en el compartido ya los creó un superusuario.
/// </summary>
public sealed class ContenedorConPropietarioSinSuperusuario : IAsyncLifetime
{
    public const string Propietario = "mesapartes_owner";
    public const string Base = "mesapartes";

    private readonly PostgreSqlContainer _contenedor = new PostgreSqlBuilder("postgres:18").Build();

    public async ValueTask InitializeAsync()
    {
        await _contenedor.StartAsync();
        await EjecutarAsync("postgres", "postgres", $"CREATE ROLE {Propietario} LOGIN CREATEROLE CREATEDB;");
        await EjecutarAsync("postgres", "postgres", $"CREATE DATABASE {Base} OWNER {Propietario};");
    }

    public async ValueTask DisposeAsync() => await _contenedor.DisposeAsync();

    /// <summary>Ejecuta SQL con psql dentro del contenedor como el usuario indicado y devuelve el resultado sin lanzar.</summary>
    public async Task<ExecResult> IntentarAsync(string usuario, string baseDeDatos, string sql, CancellationToken cancelacion = default)
        => await _contenedor.ExecAsync(
            ["psql", "--username", usuario, "--dbname", baseDeDatos, "-v", "ON_ERROR_STOP=1", "-t", "-A", "-c", sql], cancelacion);

    /// <summary>Ejecuta SQL y falla si psql informa un error.</summary>
    public async Task<string> EjecutarAsync(string usuario, string baseDeDatos, string sql, CancellationToken cancelacion = default)
    {
        var resultado = await IntentarAsync(usuario, baseDeDatos, sql, cancelacion);
        return resultado.ExitCode == 0
            ? resultado.Stdout.Trim()
            : throw new InvalidOperationException($"psql falló como {usuario}: {resultado.Stderr}");
    }
}

/// <summary>
/// Corrección de T031 (hallada al ejecutar <c>roles.sql</c> en Neon, T039): el script debe funcionar con el propietario de
/// la base aunque no sea superusuario, seguir siendo idempotente y fallar si un rol queda con atributos peligrosos.
/// </summary>
public sealed class RolesConPropietarioSinSuperusuarioTests(ContenedorConPropietarioSinSuperusuario contenedor)
    : IClassFixture<ContenedorConPropietarioSinSuperusuario>
{
    private static readonly string Roles = AccesorioPostgres.LeerScript("roles.sql");

    private const string ConsultaDeAtributosSeguros =
        "SELECT count(*) FROM pg_roles WHERE rolname IN ('mpv_migrador', 'mpv_app', 'mpv_hangfire', 'mpv_cifrado') " +
        "AND NOT rolsuper AND NOT rolbypassrls AND NOT rolcreatedb AND NOT rolcreaterole AND NOT rolreplication";

    [Fact]
    public async Task El_propietario_sin_superusuario_ejecuta_el_script_y_lo_repite_sin_error()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        var propietario = ContenedorConPropietarioSinSuperusuario.Propietario;
        var baseDeDatos = ContenedorConPropietarioSinSuperusuario.Base;

        Assert.Equal("f", await contenedor.EjecutarAsync(
            propietario, baseDeDatos, $"SELECT rolsuper FROM pg_roles WHERE rolname = '{propietario}'", cancelacion));

        await contenedor.EjecutarAsync(propietario, baseDeDatos, Roles, cancelacion);
        await contenedor.EjecutarAsync(propietario, baseDeDatos, Roles, cancelacion);

        Assert.Equal("4", await contenedor.EjecutarAsync(propietario, baseDeDatos, ConsultaDeAtributosSeguros, cancelacion));
    }

    [Fact]
    public async Task El_script_deja_el_esquema_de_Hangfire_y_los_privilegios_por_defecto_del_migrador()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        var propietario = ContenedorConPropietarioSinSuperusuario.Propietario;
        var baseDeDatos = ContenedorConPropietarioSinSuperusuario.Base;
        await contenedor.EjecutarAsync(propietario, baseDeDatos, Roles, cancelacion);

        Assert.Equal("mpv_hangfire", await contenedor.EjecutarAsync(
            propietario, baseDeDatos, "SELECT nspowner::regrole FROM pg_namespace WHERE nspname = 'hangfire'", cancelacion));
        Assert.Equal("1", await contenedor.EjecutarAsync(
            propietario,
            baseDeDatos,
            "SELECT count(*) FROM pg_default_acl d JOIN pg_roles r ON r.oid = d.defaclrole " +
            "WHERE r.rolname = 'mpv_migrador' AND d.defaclobjtype = 'r'",
            cancelacion));
    }

    [Fact]
    public async Task El_script_falla_si_un_rol_tiene_un_atributo_peligroso()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        var propietario = ContenedorConPropietarioSinSuperusuario.Propietario;
        var baseDeDatos = ContenedorConPropietarioSinSuperusuario.Base;
        await contenedor.EjecutarAsync(propietario, baseDeDatos, Roles, cancelacion);

        // Un superusuario le da a mpv_app un atributo que el propietario sin superusuario no podría quitar.
        await contenedor.EjecutarAsync("postgres", "postgres", "ALTER ROLE mpv_app CREATEDB;", cancelacion);
        try
        {
            var resultado = await contenedor.IntentarAsync(propietario, baseDeDatos, Roles, cancelacion);

            Assert.NotEqual(0, resultado.ExitCode);
            Assert.Contains("atributos no permitidos", resultado.Stderr, StringComparison.Ordinal);
        }
        finally
        {
            await contenedor.EjecutarAsync("postgres", "postgres", "ALTER ROLE mpv_app NOCREATEDB;", cancelacion);
        }
    }
}
