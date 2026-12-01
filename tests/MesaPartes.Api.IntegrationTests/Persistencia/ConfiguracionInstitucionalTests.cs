using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

/// <summary>
/// T122 (FR-027 a FR-031, principio II): las tablas <c>areas</c>, <c>perfiles_personal</c>, <c>horarios_tramos</c> y
/// <c>dias_inhabiles</c> aíslan por institución con RLS y la base impone el nombre de área único sin distinguir mayúsculas, el
/// cierre posterior a la apertura y un día inhábil por fecha.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class ConfiguracionInstitucionalTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync() => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task Cada_institucion_solo_ve_sus_areas_horarios_y_dias_inhabiles()
    {
        await EjecutarComoAsync(_escenario.InstitucionA, $"""
            INSERT INTO areas (id, institucion_id, nombre, activa) VALUES (gen_random_uuid(), '{_escenario.InstitucionA}', 'Archivo', true);
            INSERT INTO horarios_tramos (id, institucion_id, dia_semana, hora_apertura, hora_cierre)
                VALUES (gen_random_uuid(), '{_escenario.InstitucionA}', 1, '08:00', '13:00');
            INSERT INTO dias_inhabiles (id, institucion_id, fecha, motivo)
                VALUES (gen_random_uuid(), '{_escenario.InstitucionA}', '2026-12-25', 'Navidad');
            """);

        foreach (var tabla in new[] { "areas", "horarios_tramos", "dias_inhabiles" })
        {
            Assert.Equal(1L, await ContarComoAsync(_escenario.InstitucionA, tabla));
            Assert.Equal(0L, await ContarComoAsync(_escenario.InstitucionB, tabla));
        }

        // Una institución no puede escribir filas de otra: la política lo impide (falla cerrada).
        var intruso = await Assert.ThrowsAsync<PostgresException>(() => EjecutarComoAsync(_escenario.InstitucionB,
            $"INSERT INTO areas (id, institucion_id, nombre, activa) VALUES (gen_random_uuid(), '{_escenario.InstitucionA}', 'Robada', true);"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, intruso.SqlState);
    }

    [Fact]
    public async Task El_nombre_del_area_es_unico_por_institucion_sin_distinguir_mayusculas_y_se_repite_en_otra()
    {
        await EjecutarComoAsync(_escenario.InstitucionA,
            $"INSERT INTO areas (id, institucion_id, nombre, activa) VALUES (gen_random_uuid(), '{_escenario.InstitucionA}', 'Mesa de Partes', true);");

        var repetida = await Assert.ThrowsAsync<PostgresException>(() => EjecutarComoAsync(_escenario.InstitucionA,
            $"INSERT INTO areas (id, institucion_id, nombre, activa) VALUES (gen_random_uuid(), '{_escenario.InstitucionA}', 'MESA DE PARTES', true);"));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, repetida.SqlState);

        await EjecutarComoAsync(_escenario.InstitucionB,
            $"INSERT INTO areas (id, institucion_id, nombre, activa) VALUES (gen_random_uuid(), '{_escenario.InstitucionB}', 'Mesa de Partes', true);");
        Assert.Equal(1L, await ContarComoAsync(_escenario.InstitucionB, "areas"));
    }

    [Fact]
    public async Task La_base_rechaza_un_cierre_anterior_a_la_apertura_y_dias_de_la_semana_invalidos()
    {
        var cierreMalo = await Assert.ThrowsAsync<PostgresException>(() => EjecutarComoAsync(_escenario.InstitucionA, $"""
            INSERT INTO horarios_tramos (id, institucion_id, dia_semana, hora_apertura, hora_cierre)
                VALUES (gen_random_uuid(), '{_escenario.InstitucionA}', 1, '13:00', '08:00');
            """));
        var diaMalo = await Assert.ThrowsAsync<PostgresException>(() => EjecutarComoAsync(_escenario.InstitucionA, $"""
            INSERT INTO horarios_tramos (id, institucion_id, dia_semana, hora_apertura, hora_cierre)
                VALUES (gen_random_uuid(), '{_escenario.InstitucionA}', 8, '08:00', '13:00');
            """));

        Assert.Equal(PostgresErrorCodes.CheckViolation, cierreMalo.SqlState);
        Assert.Equal(PostgresErrorCodes.CheckViolation, diaMalo.SqlState);
    }

    [Fact]
    public async Task Un_dia_inhabil_por_fecha_en_cada_institucion()
    {
        await EjecutarComoAsync(_escenario.InstitucionA,
            $"INSERT INTO dias_inhabiles (id, institucion_id, fecha, motivo) VALUES (gen_random_uuid(), '{_escenario.InstitucionA}', '2026-12-25', 'Navidad');");

        var repetido = await Assert.ThrowsAsync<PostgresException>(() => EjecutarComoAsync(_escenario.InstitucionA,
            $"INSERT INTO dias_inhabiles (id, institucion_id, fecha, motivo) VALUES (gen_random_uuid(), '{_escenario.InstitucionA}', '2026-12-25', 'Otro');"));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, repetido.SqlState);

        await EjecutarComoAsync(_escenario.InstitucionB,
            $"INSERT INTO dias_inhabiles (id, institucion_id, fecha, motivo) VALUES (gen_random_uuid(), '{_escenario.InstitucionB}', '2026-12-25', 'Navidad');");
    }

    private async Task EjecutarComoAsync(Guid institucion, string sql)
    {
        await using var conexion = await _escenario.AbrirComoAplicacionAsync("institucion", institucion);
        await using var comando = new NpgsqlCommand(sql, conexion);
        await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private async Task<long> ContarComoAsync(Guid institucion, string tabla)
    {
        await using var conexion = await _escenario.AbrirComoAplicacionAsync("institucion", institucion);
        await using var comando = new NpgsqlCommand($"SELECT count(*) FROM {tabla}", conexion);
        return (long)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
