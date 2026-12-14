using System.Globalization;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

/// <summary>
/// T486 (enmienda 32, FR-309, FR-313): la migración del modelo del legajo, con datos viejos. Parte de la última migración anterior
/// con un paso de ruta y un trámite congelado que dicen <c>atender</c>, y comprueba que la migración los convierte a
/// <c>revisar_visto_bueno</c> aunque las tablas fuercen RLS (el migrador es el dueño de las tablas), que la acción antigua ya no es
/// válida y que el rol de adjunto <c>interno</c> pasa la restricción.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class MigracionDelModeloDelLegajoTests(AccesorioPostgres postgres)
{
    /// <summary>La última migración anterior a la de esta enmienda.</summary>
    private const string MigracionAnterior = "20261214115659_TextosLegalesSinCelular";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task La_migracion_convierte_atender_en_revisar_visto_bueno_y_acepta_el_rol_interno()
    {
        var nombre = "t486_" + Guid.NewGuid().ToString("N")[..16];
        await postgres.CrearBaseConRolesAsync(nombre, Ct);
        var opciones = new DbContextOptionsBuilder<MesaPartesDbContext>()
            .UseNpgsql(postgres.CadenaDeConexionPara(nombre, RolDeBaseDeDatos.Migrador)).Options;
        await using var contexto = new MesaPartesDbContext(opciones, new ContextoDeInstitucion(), new RelojSimulado());
        await contexto.GetService<IMigrator>().MigrateAsync(MigracionAnterior, Ct);

        var institucion = Guid.NewGuid();
        await using (var propietario = new NpgsqlConnection(postgres.CadenaDeConexionPara(nombre, RolDeBaseDeDatos.Propietario)))
        {
            await propietario.OpenAsync(Ct);
            await EjecutarAsync(propietario, "SET session_replication_role = replica");
            await SembrarAsync(propietario, "pasos_ruta", new() { ["institucion_id"] = $"'{institucion}'", ["accion"] = "'atender'" });
            await SembrarAsync(propietario, "expedientes", new()
            {
                ["institucion_id"] = $"'{institucion}'",
                ["estado"] = "'derivado'",
                ["tramite_congelado"] =
                    "'{\"ruta\":[{\"orden\":1,\"areaId\":\"00000000-0000-0000-0000-000000000001\",\"accion\":\"revisar_requisitos\"}," +
                    "{\"orden\":2,\"areaId\":\"00000000-0000-0000-0000-000000000002\",\"accion\":\"atender\"}]}'::jsonb",
            });
        }

        await contexto.Database.MigrateAsync(Ct);

        await using var comprobador = new NpgsqlConnection(postgres.CadenaDeConexionPara(nombre, RolDeBaseDeDatos.Propietario));
        await comprobador.OpenAsync(Ct);
        Assert.Equal(1, await ContarAsync(comprobador, "SELECT count(*) FROM pasos_ruta WHERE accion = 'revisar_visto_bueno'"));
        Assert.Equal(0, await ContarAsync(comprobador, "SELECT count(*) FROM pasos_ruta WHERE accion = 'atender'"));
        Assert.Equal(1, await ContarAsync(comprobador,
            "SELECT count(*) FROM expedientes WHERE tramite_congelado::text LIKE '%\"accion\": \"revisar_visto_bueno\"%' " +
            "AND tramite_congelado::text NOT LIKE '%atender%'"));
        Assert.Equal(1, await ContarAsync(comprobador,
            "SELECT count(*) FROM pg_constraint WHERE conname = 'ck_adjuntos_rol' AND pg_get_constraintdef(oid) LIKE '%''interno''%'"));
        Assert.Equal(1, await ContarAsync(comprobador,
            "SELECT count(*) FROM pg_constraint WHERE conname = 'ck_pasos_ruta_accion' " +
            "AND pg_get_constraintdef(oid) LIKE '%revisar_visto_bueno%' AND pg_get_constraintdef(oid) NOT LIKE '%atender%'"));

        // Las tablas siguen forzando RLS después de la migración: el dueño no las lee sin contexto de institución.
        Assert.Equal(2, await ContarAsync(comprobador,
            "SELECT count(*) FROM pg_class WHERE relname IN ('pasos_ruta', 'expedientes') AND relforcerowsecurity"));
    }

    private static async Task EjecutarAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        await comando.ExecuteNonQueryAsync(Ct);
    }

    private static async Task<long> ContarAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(Ct), CultureInfo.InvariantCulture);
    }

    /// <summary>Inserta una fila rellenando con valores de relleno las columnas obligatorias sin valor por defecto.</summary>
    private static async Task SembrarAsync(NpgsqlConnection conexion, string tabla, Dictionary<string, string> valores)
    {
        var columnas = new List<(string Nombre, string Tipo)>();
        await using (var consulta = new NpgsqlCommand(
            "SELECT column_name, data_type FROM information_schema.columns WHERE table_name = @t AND table_schema = 'public' " +
            "AND is_nullable = 'NO' AND column_default IS NULL AND is_identity = 'NO'", conexion))
        {
            consulta.Parameters.AddWithValue("t", tabla);
            await using var lector = await consulta.ExecuteReaderAsync(Ct);
            while (await lector.ReadAsync(Ct))
            {
                columnas.Add((lector.GetString(0), lector.GetString(1)));
            }
        }

        var nombres = columnas.Select(c => c.Nombre).Union(valores.Keys).Distinct().ToList();
        var literales = nombres.Select(n => valores.TryGetValue(n, out var v) ? v : Relleno(columnas.Single(c => c.Nombre == n).Tipo));
        await EjecutarAsync(conexion, $"INSERT INTO {tabla} ({string.Join(", ", nombres)}) VALUES ({string.Join(", ", literales)})");
    }

    private static string Relleno(string tipo) => tipo switch
    {
        "uuid" => "gen_random_uuid()",
        "integer" or "smallint" or "bigint" => "1",
        "numeric" => "0",
        "boolean" => "false",
        "date" => "current_date",
        "bytea" => "'\\x00'::bytea",
        "jsonb" => "'{}'::jsonb",
        _ when tipo.StartsWith("timestamp", StringComparison.Ordinal) => "now()",
        _ => "'x'",
    };
}
