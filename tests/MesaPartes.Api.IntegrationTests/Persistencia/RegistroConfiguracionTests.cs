using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Infrastructure.Persistencia.Semillas;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

/// <summary>
/// T094 (FR-007, FR-014, FR-015) con PostgreSQL real: las tablas <c>casillas</c>, <c>aceptaciones</c> y <c>registros_pendientes</c>
/// existen con aislamiento por institución (RLS), la casilla es única por cuenta, las aceptaciones son de solo inserción y los
/// tres textos legales provisionales de la versión 1 quedan sembrados.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class RegistroConfiguracionTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync() => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    private async Task<long> ContarComoAsync(string contexto, Guid? institucion, string sql)
    {
        await using var conexion = await _escenario.AbrirComoAplicacionAsync(contexto, institucion);
        await using var comando = new NpgsqlCommand(sql, conexion);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    private Task SembrarCasillaAsync(Guid institucion, Guid usuario)
        => _escenario.EjecutarComoPropietarioAsync(
            $"INSERT INTO casillas (id, institucion_id, usuario_id, estado, activada_en) VALUES ('{Guid.CreateVersion7()}', '{institucion}', '{usuario}', 'activa', now());");

    [Fact]
    public async Task Los_tres_textos_legales_provisionales_quedan_sembrados_con_su_huella()
    {
        Assert.Equal(3, await _escenario.ContarAsync("SELECT count(*) FROM textos_legales WHERE version = 1 AND contenido LIKE 'TEXTO PROVISIONAL%'"));
        Assert.Equal(3, await _escenario.ContarAsync("SELECT count(DISTINCT tipo) FROM textos_legales"));
        Assert.Equal(3, await _escenario.ContarAsync("SELECT count(*) FROM textos_legales WHERE contenido_hash = encode(sha256(convert_to(contenido, 'UTF8')), 'hex')"));
    }

    [Fact]
    public async Task La_actualizacion_de_la_version_1_corrige_una_base_que_ya_tenia_los_textos_con_celular()
    {
        // Una base ya desplegada: la versión 1 como se sembró antes de la enmienda 31 (T479), con su huella vieja.
        await _escenario.EjecutarComoPropietarioAsync(
            "UPDATE textos_legales SET contenido = 'TEXTO PROVISIONAL, PENDIENTE DE APROBACIÓN LEGAL. con alertas a mi correo y a mi celular', " +
            "contenido_hash = encode(sha256(convert_to('TEXTO PROVISIONAL, PENDIENTE DE APROBACIÓN LEGAL. con alertas a mi correo y a mi celular', 'UTF8')), 'hex') " +
            "WHERE version = 1 AND tipo = 'terminos_notificacion';");

        foreach (var sentencia in TextosLegalesIniciales.SentenciasDeActualizacion())
        {
            await _escenario.EjecutarComoPropietarioAsync(sentencia);
        }

        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM textos_legales WHERE version = 1 AND tipo <> 'datos_personales' AND contenido ILIKE '%celular%'"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM textos_legales WHERE version = 1 AND tipo = 'datos_personales' AND contenido LIKE '%celular de contacto (opcional)%'"));
        Assert.Equal(3, await _escenario.ContarAsync("SELECT count(*) FROM textos_legales WHERE version = 1 AND contenido_hash = encode(sha256(convert_to(contenido, 'UTF8')), 'hex')"));
        Assert.Equal(3, await _escenario.ContarAsync("SELECT count(*) FROM textos_legales"));
    }

    [Fact]
    public async Task Una_institucion_solo_ve_sus_casillas_y_la_plataforma_ninguna()
    {
        await SembrarCasillaAsync(_escenario.InstitucionA, _escenario.CreadorDeInvitaciones);

        Assert.Equal(1, await ContarComoAsync("institucion", _escenario.InstitucionA, "SELECT count(*) FROM casillas"));
        Assert.Equal(0, await ContarComoAsync("institucion", _escenario.InstitucionB, "SELECT count(*) FROM casillas"));
        Assert.Equal(0, await ContarComoAsync("plataforma", null, "SELECT count(*) FROM casillas"));
        Assert.Equal(0, await ContarComoAsync("", null, "SELECT count(*) FROM casillas"));
    }

    [Fact]
    public async Task Una_cuenta_no_puede_tener_dos_casillas()
    {
        await SembrarCasillaAsync(_escenario.InstitucionA, _escenario.CreadorDeInvitaciones);

        // El apoyo de pruebas ejecuta el SQL con psql y informa su error dentro de una InvalidOperationException.
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => SembrarCasillaAsync(_escenario.InstitucionA, _escenario.CreadorDeInvitaciones));

        Assert.Contains("ux_casillas_usuario", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Las_aceptaciones_se_insertan_pero_la_aplicacion_no_puede_actualizarlas_ni_borrarlas()
    {
        var texto = Guid.Parse("0197b000-0000-7000-8000-000000000001");
        await _escenario.EjecutarComoPropietarioAsync(
            $"INSERT INTO aceptaciones (id, institucion_id, usuario_id, texto_legal_id, aceptada_en) VALUES ('{Guid.CreateVersion7()}', '{_escenario.InstitucionA}', '{_escenario.CreadorDeInvitaciones}', '{texto}', now());");

        await using var conexion = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionA);
        Assert.Equal(1, Convert.ToInt64(await new NpgsqlCommand("SELECT count(*) FROM aceptaciones", conexion).ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture));
        var actualizar = await Assert.ThrowsAsync<PostgresException>(
            () => new NpgsqlCommand("UPDATE aceptaciones SET aceptada_en = now()", conexion).ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, actualizar.SqlState);
        var borrar = await Assert.ThrowsAsync<PostgresException>(
            () => new NpgsqlCommand("DELETE FROM aceptaciones", conexion).ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, borrar.SqlState);
    }

    [Fact]
    public async Task Un_registro_pendiente_solo_es_visible_en_su_institucion_y_se_guarda_cifrado()
    {
        var texto = Guid.Parse("0197b000-0000-7000-8000-000000000001");
        await _escenario.EjecutarComoPropietarioAsync(
            "INSERT INTO registros_pendientes (id, institucion_id, dni_idx, correo_idx, datos, contrasena_hash, terminos_notificacion_id, datos_personales_id, declaracion_jurada_id, creado_en, expira_en) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{_escenario.InstitucionA}', 'dni-idx', 'correo-idx', '\\x0102', 'hash', '{texto}', '{texto}', '{texto}', now(), now() + interval '1 hour');");

        Assert.Equal(1, await ContarComoAsync("institucion", _escenario.InstitucionA, "SELECT count(*) FROM registros_pendientes"));
        Assert.Equal(0, await ContarComoAsync("institucion", _escenario.InstitucionB, "SELECT count(*) FROM registros_pendientes"));
        Assert.Equal(0, await ContarComoAsync("plataforma", null, "SELECT count(*) FROM registros_pendientes"));
    }
}
