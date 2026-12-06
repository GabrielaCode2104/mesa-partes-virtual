using System.Net;
using System.Text.RegularExpressions;
using MesaPartes.Api;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Mensajeria;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Invitaciones;

/// <summary>
/// T064 (FR-044, R-19, P026) con PostgreSQL real: el disparador que impide dejar menos de dos superadministradores activos
/// cuando ya hay dos, la tabla de plataforma <c>invitaciones_plataforma</c> y su RLS, el comando de configuración inicial
/// (solo si no existe ningún superadministrador) y la activación de un superadministrador con DNI, celular, contraseña y
/// segundo factor obligatorio. Fallan hasta que T065 los cree.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class MinimoDeSuperadministradoresTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Admin = "admin";
    private const string CorreosIniciales = "Ana Torres Ríos <ana.torres@plataforma.pe>, beto.salas@plataforma.pe";

    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync() => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    // ---------- disparador del mínimo ----------

    [Fact]
    public async Task Con_exactamente_dos_activos_no_se_puede_desactivar_degradar_ni_borrar_a_un_superadministrador()
    {
        var (uno, _) = await SembrarAsync(2);
        await using var conexion = await _escenario.AbrirComoAplicacionAsync("plataforma", null);

        await AfirmarBloqueoAsync(conexion, $"UPDATE usuarios SET estado = 'de_baja' WHERE id = '{uno}'");
        await AfirmarBloqueoAsync(conexion, $"UPDATE usuarios SET es_superadministrador = false WHERE id = '{uno}'");
        await AfirmarBloqueoAsync(conexion, $"DELETE FROM usuarios WHERE id = '{uno}'");
        Assert.Equal(2, await _escenario.ContarAsync("SELECT count(*) FROM usuarios WHERE es_superadministrador AND estado = 'activo'"));
    }

    [Fact]
    public async Task Con_tres_activos_se_puede_desactivar_uno_pero_luego_no_el_siguiente()
    {
        var (uno, dos) = await SembrarAsync(3);
        await using var conexion = await _escenario.AbrirComoAplicacionAsync("plataforma", null);

        Assert.Equal(1, await EjecutarAsync(conexion, $"UPDATE usuarios SET estado = 'de_baja' WHERE id = '{uno}'"));
        await AfirmarBloqueoAsync(conexion, $"UPDATE usuarios SET estado = 'de_baja' WHERE id = '{dos}'");
    }

    [Fact]
    public async Task Con_menos_de_dos_activos_el_arranque_no_se_bloquea()
    {
        var (uno, _) = await SembrarAsync(1);
        await using var conexion = await _escenario.AbrirComoAplicacionAsync("plataforma", null);

        Assert.Equal(1, await EjecutarAsync(conexion, $"UPDATE usuarios SET estado = 'de_baja' WHERE id = '{uno}'"));
    }

    [Fact]
    public async Task Los_demas_cambios_de_un_superadministrador_y_las_altas_no_se_bloquean()
    {
        var (uno, _) = await SembrarAsync(2);
        await using var conexion = await _escenario.AbrirComoAplicacionAsync("plataforma", null);

        Assert.Equal(1, await EjecutarAsync(conexion, $"UPDATE usuarios SET intentos_fallidos = 3, segundo_factor_activo = true WHERE id = '{uno}'"));
        Assert.Equal(1, await EjecutarAsync(conexion, InsertarSuperadministrador(Guid.CreateVersion7(), "dni-nuevo")));
    }

    [Fact]
    public async Task Un_usuario_de_institucion_no_se_ve_afectado_por_la_regla()
    {
        await SembrarAsync(2);
        var deInstitucion = Guid.CreateVersion7();
        await _escenario.EjecutarComoPropietarioAsync(
            $"""
            SET session_replication_role = replica;
            INSERT INTO usuarios (id, institucion_id, dni_idx, correo_idx, dni, nombres, correo, celular, correo_verificado,
                celular_verificado, segundo_factor_activo, intentos_fallidos, estado, es_superadministrador, creado_en)
            VALUES ('{deInstitucion}', '{_escenario.InstitucionA}', 'dni-i', 'c-i', '\x01', '\x02', '\x03', '\x04', false, false, false, 0, 'activo', false, now());
            """);
        await using var conexion = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionA);

        Assert.Equal(1, await EjecutarAsync(conexion, $"UPDATE usuarios SET estado = 'de_baja' WHERE id = '{deInstitucion}'"));
    }

    // ---------- tabla de plataforma ----------

    [Fact]
    public async Task invitaciones_plataforma_solo_existe_en_el_contexto_de_plataforma()
    {
        await _escenario.EjecutarComoPropietarioAsync(
            $"""
            INSERT INTO invitaciones_plataforma (id, nombres, correo, correo_idx, token_hash, expira_en, creada_en)
            VALUES ('{Guid.CreateVersion7()}', '\x01', '\x02', 'idx', 'hash', now() + interval '72 hours', now());
            """);

        await using (var plataforma = await _escenario.AbrirComoAplicacionAsync("plataforma", null))
        {
            Assert.Equal(1, await EscalarAsync(plataforma, "SELECT count(*) FROM invitaciones_plataforma"));
        }

        await using (var institucion = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionA))
        {
            Assert.Equal(0, await EscalarAsync(institucion, "SELECT count(*) FROM invitaciones_plataforma"));
            var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
                institucion,
                $"INSERT INTO invitaciones_plataforma (id, nombres, correo, correo_idx, token_hash, expira_en, creada_en) VALUES ('{Guid.CreateVersion7()}', '\\x01', '\\x02', 'i2', 'h2', now(), now())"));
            Assert.Equal("42501", error.SqlState);
        }

        await using var sinContexto = new NpgsqlConnection(postgres.CadenaDeConexionPara(await NombreDeLaBaseAsync(), Soporte.RolDeBaseDeDatos.Aplicacion));
        await sinContexto.OpenAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, await EscalarAsync(sinContexto, "SELECT count(*) FROM invitaciones_plataforma"));
    }

    // ---------- comando de configuración inicial ----------

    [Fact]
    public async Task El_comando_crea_las_dos_invitaciones_con_su_correo_y_su_enlace_en_el_acceso_de_plataforma()
    {
        var resultado = await _escenario.ConfigurarPlataformaAsync(CorreosIniciales);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        Assert.Equal(2, await _escenario.ContarAsync(
            $"SELECT count(*) FROM invitaciones_plataforma WHERE usada_en IS NULL AND expira_en = '{_escenario.Reloj.AhoraUtc.AddHours(72).UtcDateTime:yyyy-MM-dd HH:mm:ss.ffffff+00}'"));
        await _escenario.EnviarMensajesPendientesAsync();
        var correos = _escenario.Buzon.Mensajes.Where(m => m.Canal == CanalDeMensaje.Correo).ToList();
        Assert.Equal(["ana.torres@plataforma.pe", "beto.salas@plataforma.pe"], correos.Select(m => m.Destinatario).Order());
        Assert.All(correos, m => Assert.Matches($"https://admin\\.{Regex.Escape(EscenarioDeInvitaciones.Dominio)}/invitacion#token=[A-Za-z0-9_-]{{20,}}", m.Texto));

        var token = await _escenario.TokenEnviadoAAsync("ana.torres@plataforma.pe");
        var consulta = await EscenarioDeInvitaciones.JsonAsync(
            await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/consultar", Admin, new { token }));
        Assert.Equal("Ana Torres Ríos", consulta.GetProperty("nombres").GetString());
        Assert.Equal("superadministrador", consulta.GetProperty("rol").GetString());
        // T398 (enmienda 19): `institucion` es obligatorio y anulable en el contrato, así que viene en null y no ausente.
        Assert.True(consulta.TryGetProperty("institucion", out var institucion), "Falta la propiedad institucion.");
        Assert.Equal(System.Text.Json.JsonValueKind.Null, institucion.ValueKind);
        // Solo queda el hash del token.
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM invitaciones_plataforma WHERE token_hash = '{token}'"));
    }

    [Fact]
    public async Task El_comando_falla_sin_crear_nada_si_ya_existe_un_superadministrador()
    {
        await SembrarAsync(1);

        var resultado = await _escenario.ConfigurarPlataformaAsync(CorreosIniciales);

        Assert.Equal("configuracion_inicial_ya_realizada", resultado.Error!.Codigo);
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM invitaciones_plataforma"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("solo.uno@plataforma.pe")]
    [InlineData("uno@plataforma.pe, dos@plataforma.pe, tres@plataforma.pe")]
    [InlineData("uno@plataforma.pe, UNO@plataforma.pe")]
    [InlineData("uno@plataforma.pe, no-es-un-correo")]
    public async Task El_comando_exige_exactamente_dos_correos_distintos_y_validos(string configuracion)
    {
        var resultado = await _escenario.ConfigurarPlataformaAsync(configuracion);

        Assert.Equal("configuracion_invalida", resultado.Error!.Codigo);
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM invitaciones_plataforma"));
    }

    [Fact]
    public async Task Repetir_el_comando_antes_de_activar_invalida_las_invitaciones_anteriores()
    {
        await _escenario.ConfigurarPlataformaAsync(CorreosIniciales);
        var viejo = await _escenario.TokenEnviadoAAsync("ana.torres@plataforma.pe");

        _escenario.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        Assert.True((await _escenario.ConfigurarPlataformaAsync(CorreosIniciales)).EsExito);
        var nuevo = await _escenario.TokenEnviadoAAsync("ana.torres@plataforma.pe");

        Assert.NotEqual(viejo, nuevo);
        Assert.Equal(HttpStatusCode.NotFound, (await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/consultar", Admin, new { token = viejo })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/consultar", Admin, new { token = nuevo })).StatusCode);
        var ahora = _escenario.Reloj.AhoraUtc.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.ffffff+00", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(4, await _escenario.ContarAsync("SELECT count(*) FROM invitaciones_plataforma"));
        Assert.Equal(2, await _escenario.ContarAsync($"SELECT count(*) FROM invitaciones_plataforma WHERE usada_en IS NULL AND expira_en > '{ahora}'"));
    }

    // ---------- activación del superadministrador ----------

    [Fact]
    public async Task Activar_un_superadministrador_pide_dni_celular_y_contrasena_sin_codigos_y_exige_el_segundo_factor()
    {
        await _escenario.ConfigurarPlataformaAsync(CorreosIniciales);
        var token = await _escenario.TokenEnviadoAAsync("ana.torres@plataforma.pe");

        var codigos = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/codigos", Admin, new { token, dni = "70000001", celular = "987654321" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, codigos.StatusCode);

        var respuesta = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", Admin, new
        {
            token, dni = "70000001", celular = "987654321", contrasena = EscenarioDeInvitaciones.Contrasena,
        });

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("pendiente_configurar_segundo_factor", cuerpo.GetProperty("estado").GetString());
        Assert.Equal("superadministrador", cuerpo.GetProperty("roles")[0].GetString());
        Assert.Equal(1, await _escenario.ContarAsync(
            "SELECT count(*) FROM usuarios WHERE es_superadministrador AND institucion_id IS NULL AND correo_verificado AND NOT celular_verificado AND NOT segundo_factor_activo"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM invitaciones_plataforma WHERE usada_en IS NOT NULL AND usuario_id IS NOT NULL"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM auditoria WHERE accion = 'personal.invitacion_activada' AND institucion_id IS NULL"));

        // Configura el segundo factor desde esa sesión y queda activa.
        var cookie = EscenarioDeInvitaciones.CookieDe(respuesta);
        var configuracion = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Post, "/cuenta/segundo-factor", Admin, null, cookie));
        var clave = Regex.Replace(configuracion.GetProperty("claveManual").GetString()!, @"\s", string.Empty);
        var codigo = Totp.Calcular(Base32.Decodificar(clave), Totp.PasoDe(_escenario.Reloj.AhoraUtc));
        var confirmacion = await _escenario.PedirAsync(HttpMethod.Post, "/cuenta/segundo-factor/confirmar", Admin, new { codigo }, cookie);
        Assert.Equal(HttpStatusCode.OK, confirmacion.StatusCode);
        Assert.Equal("activa", (await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, "/auth/sesion", Admin, null, cookie))).GetProperty("estado").GetString());
    }

    [Fact]
    public async Task La_invitacion_de_plataforma_es_de_un_solo_uso_y_su_token_no_sirve_en_una_institucion()
    {
        await _escenario.ConfigurarPlataformaAsync(CorreosIniciales);
        var token = await _escenario.TokenEnviadoAAsync("ana.torres@plataforma.pe");
        var activacion = new { token, dni = "70000001", celular = "987654321", contrasena = EscenarioDeInvitaciones.Contrasena };

        Assert.Equal(HttpStatusCode.NotFound, (await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/consultar", "invita-a", new { token })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", Admin, activacion)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", Admin, activacion)).StatusCode);
    }

    [Fact]
    public async Task El_token_de_una_institucion_no_sirve_en_el_acceso_de_plataforma()
    {
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, "director", "Rosa Quispe", "rosa@ejemplo.pe");

        Assert.Equal(HttpStatusCode.NotFound, (await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/consultar", Admin, new { token })).StatusCode);
    }

    [Fact]
    public async Task Dos_superadministradores_no_pueden_compartir_dni_y_la_contrasena_debil_se_rechaza()
    {
        await _escenario.ConfigurarPlataformaAsync(CorreosIniciales);
        var primero = await _escenario.TokenEnviadoAAsync("ana.torres@plataforma.pe");
        var segundo = await _escenario.TokenEnviadoAAsync("beto.salas@plataforma.pe");

        var debil = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", Admin, new { token = primero, dni = "70000001", celular = "987654321", contrasena = "corta" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, debil.StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", Admin, new { token = primero, dni = "70000001", celular = "987654321", contrasena = EscenarioDeInvitaciones.Contrasena })).StatusCode);

        var repetido = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", Admin, new { token = segundo, dni = "70000001", celular = "911111111", contrasena = EscenarioDeInvitaciones.Contrasena });
        Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
        Assert.Equal("dni_ya_registrado", (await EscenarioDeInvitaciones.JsonAsync(repetido)).GetProperty("codigo").GetString());
    }

    // ---------- Apoyo ----------

    private async Task<string> NombreDeLaBaseAsync()
    {
        await using var conexion = await _escenario.AbrirComoPropietarioAsync();
        return conexion.Database;
    }

    private async Task<(Guid Uno, Guid Dos)> SembrarAsync(int cantidad)
    {
        var ids = Enumerable.Range(0, cantidad).Select(_ => Guid.CreateVersion7()).ToList();
        var sql = "SET session_replication_role = replica;\n"
                  + string.Join('\n', ids.Select((id, i) => InsertarSuperadministrador(id, $"dni-{i}-{id:N}")));
        await _escenario.EjecutarComoPropietarioAsync(sql);
        return (ids[0], ids.Count > 1 ? ids[1] : ids[0]);
    }

    private static string InsertarSuperadministrador(Guid id, string dniIdx) => $"""
        INSERT INTO usuarios (id, institucion_id, dni_idx, correo_idx, dni, nombres, correo, celular, correo_verificado,
            celular_verificado, segundo_factor_activo, intentos_fallidos, estado, es_superadministrador, creado_en)
        VALUES ('{id}', NULL, '{dniIdx}', 'c-{dniIdx}', '\x01', '\x02', '\x03', '\x04', true, false, false, 0, 'activo', true, now());
        """;

    private static async Task AfirmarBloqueoAsync(NpgsqlConnection conexion, string sql)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(conexion, sql));
        Assert.Contains("minimo_superadministradores", error.MessageText, StringComparison.Ordinal);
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
}
