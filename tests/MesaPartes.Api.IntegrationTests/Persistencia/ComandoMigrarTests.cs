using System.Globalization;
using System.Security.Cryptography;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Testcontainers.PostgreSql;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

/// <summary>PostgreSQL 18 propio: la prueba crea los roles del clúster, como el propietario en Neon (T039).</summary>
public sealed class ContenedorParaMigrar : IAsyncLifetime
{
    private readonly PostgreSqlContainer _contenedor = new PostgreSqlBuilder("postgres:18").WithDatabase("mesapartes_entrega").Build();

    public string CadenaDeAdministracion => _contenedor.GetConnectionString();

    public ValueTask InitializeAsync() => new(_contenedor.StartAsync());

    public async ValueTask DisposeAsync() => await _contenedor.DisposeAsync();
}

/// <summary>
/// T452 (enmienda 24, R-227): el modo <c>--migrar</c> aplica las migraciones con <c>mpv_migrador</c> sobre una base con
/// <c>roles.sql</c> ya aplicado, como la de Neon, sin aplicar roles ni contraseñas; repetirlo no cambia nada. Ejecutado como
/// proceso (<c>dotnet MesaPartes.Api.dll --migrar</c>) se atiende antes de registrar los servicios: no exige claves, secretos
/// ni las cadenas de la API.
/// </summary>
public sealed class ComandoMigrarTests(ContenedorParaMigrar contenedor) : IClassFixture<ContenedorParaMigrar>
{
    private static readonly string ContrasenaDelMigrador = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    private async Task<string> PrepararRolesAsync()
    {
        await using var admin = new NpgsqlConnection(contenedor.CadenaDeAdministracion);
        await admin.OpenAsync(TestContext.Current.CancellationToken);
        await using (var roles = new NpgsqlCommand(LectorDeScripts.Leer("roles.sql"), admin))
        {
            await roles.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        await using (var contrasena = new NpgsqlCommand($"ALTER ROLE mpv_migrador PASSWORD '{ContrasenaDelMigrador}'", admin))
        {
            await contrasena.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        return new NpgsqlConnectionStringBuilder(contenedor.CadenaDeAdministracion)
        {
            Username = "mpv_migrador",
            Password = ContrasenaDelMigrador,
            Pooling = false,
        }.ConnectionString;
    }

    private static async Task<(int Codigo, string Salida, string Error)> MigrarAsync(string cadena)
    {
        using var salida = new StringWriter();
        using var error = new StringWriter();
        var configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Migrador"] = cadena })
            .Build();
        var codigo = await MigradorDeProduccion.EjecutarAsync(configuracion, salida, error, TestContext.Current.CancellationToken);
        return (codigo, salida.ToString(), error.ToString());
    }

    [Fact]
    public async Task Migra_con_mpv_migrador_deja_RLS_forzado_y_repetirlo_no_cambia_nada()
    {
        var cadena = await PrepararRolesAsync();

        var primera = await MigrarAsync(cadena);
        Assert.True(primera.Codigo == 0, primera.Error);
        Assert.Contains("migraciones aplicadas", primera.Salida, StringComparison.Ordinal);

        await using var conexion = new NpgsqlConnection(cadena);
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using (var duenas = new NpgsqlCommand(
            "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace " +
            "WHERE n.nspname = 'public' AND c.relkind = 'r' AND c.relrowsecurity AND c.relforcerowsecurity " +
            "AND pg_get_userbyid(c.relowner) = 'mpv_migrador'", conexion))
        {
            Assert.True(Convert.ToInt64(await duenas.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture) > 0);
        }

        var segunda = await MigrarAsync(cadena);
        Assert.True(segunda.Codigo == 0, segunda.Error);
        Assert.Contains("no hay migraciones pendientes", segunda.Salida, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Una_contrasena_equivocada_termina_con_1_sin_mostrarla()
    {
        await PrepararRolesAsync();
        var equivocada = new NpgsqlConnectionStringBuilder(contenedor.CadenaDeAdministracion)
        {
            Username = "mpv_migrador",
            Password = "contrasena-equivocada-9999",
            Pooling = false,
        }.ConnectionString;

        var resultado = await MigrarAsync(equivocada);

        Assert.Equal(1, resultado.Codigo);
        Assert.DoesNotContain("contrasena-equivocada-9999", resultado.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Como_proceso_sin_la_cadena_falla_sin_pedir_claves_ni_secretos()
    {
        var resultado = await ProcesoDeLaApi.EjecutarAsync(MigradorDeProduccion.Argumento, "Production");

        Assert.Equal(1, resultado.Codigo);
        Assert.Contains("ConnectionStrings:Migrador", resultado.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("Worker:SecretoOrigen", resultado.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("Cifrado:", resultado.Error, StringComparison.Ordinal);
    }
}
