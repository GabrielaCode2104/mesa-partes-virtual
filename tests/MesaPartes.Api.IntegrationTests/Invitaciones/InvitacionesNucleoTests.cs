using System.Net;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Api.IntegrationTests.Invitaciones;

/// <summary>
/// T064 (FR-001, FR-009, FR-013, FR-028) con la API real y PostgreSQL real, ajustado por T472 (enmienda 30): consulta con el token
/// en el cuerpo, envío del código del correo tras informar el DNI (sin celular), activación de una persona sin cuenta (contraseña,
/// código del correo y segundo factor obligatorio), vigencia de 72 horas, un solo uso, DNI duplicado y límites de solicitudes.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class InvitacionesNucleoTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Correo = "rosa.quispe@ejemplo.pe";
    private const string Subdominio = "invita-a";

    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync() => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    // ---------- consulta ----------

    [Fact]
    public async Task La_consulta_recibe_el_token_en_el_cuerpo_y_devuelve_solo_datos_minimos()
    {
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.AdministradorDeInstitucion, "Rosa Quispe Mamani", Correo);

        var respuesta = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/consultar", Subdominio, new { token });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("administrador_institucion", cuerpo.GetProperty("rol").GetString());
        Assert.Equal("Rosa Quispe Mamani", cuerpo.GetProperty("nombres").GetString());
        Assert.Equal("Colegio Los Andes", cuerpo.GetProperty("institucion").GetProperty("nombre").GetString());
        Assert.True(cuerpo.GetProperty("requiereDatosPersonales").GetBoolean());
        var enmascarado = cuerpo.GetProperty("correoEnmascarado").GetString()!;
        Assert.DoesNotContain("rosa.quispe", enmascarado, StringComparison.Ordinal);
        Assert.EndsWith("@ejemplo.pe", enmascarado, StringComparison.Ordinal);
        Assert.DoesNotContain(token, await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task El_token_nunca_se_acepta_en_la_ruta_ni_en_la_consulta()
    {
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.Director, "Rosa Quispe", Correo);

        var enLaConsulta = await _escenario.PedirAsync(HttpMethod.Get, $"/invitaciones/consultar?token={token}", Subdominio);
        var enLaRuta = await _escenario.PedirAsync(HttpMethod.Get, $"/invitaciones/{token}", Subdominio);
        var cuerpoVacio = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/consultar", Subdominio, new { });

        Assert.Contains(enLaConsulta.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
        Assert.Equal(HttpStatusCode.NotFound, enLaRuta.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, cuerpoVacio.StatusCode);
    }

    [Fact]
    public async Task Un_token_inexistente_o_de_otra_institucion_responde_404_invitacion_invalida()
    {
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.Director, "Rosa Quispe", Correo);

        var inventado = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/consultar", Subdominio, new { token = "token-inventado-0123456789" });
        var deOtraInstitucion = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/consultar", "invita-b", new { token });

        foreach (var respuesta in new[] { inventado, deOtraInstitucion })
        {
            Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
            Assert.Equal("invitacion_invalida", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString());
        }
    }

    // ---------- vigencia ----------

    [Fact]
    public async Task La_invitacion_vale_72_horas()
    {
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.MesaDePartes, "Rosa Quispe", Correo);
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM invitaciones WHERE expira_en = '{_escenario.Reloj.AhoraUtc.AddHours(72).UtcDateTime:yyyy-MM-dd HH:mm:ss.ffffff+00}'"));

        _escenario.Reloj.Avanzar(TimeSpan.FromHours(72).Subtract(TimeSpan.FromSeconds(1)));
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/consultar", Subdominio, new { token })).StatusCode);

        _escenario.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        var vencida = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/consultar", Subdominio, new { token });
        Assert.Equal(HttpStatusCode.NotFound, vencida.StatusCode);
        Assert.Equal("invitacion_invalida", (await EscenarioDeInvitaciones.JsonAsync(vencida)).GetProperty("codigo").GetString());
    }

    [Fact]
    public async Task En_la_base_solo_queda_el_hash_del_token_y_los_datos_de_la_persona_van_cifrados()
    {
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.Director, "Rosa Quispe Mamani", Correo);

        await using var conexion = await _escenario.AbrirComoPropietarioAsync();
        await using var comando = new Npgsql.NpgsqlCommand("SELECT token_hash, encode(nombres, 'escape'), encode(correo, 'escape') FROM invitaciones", conexion);
        await using var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        Assert.True(await lector.ReadAsync(TestContext.Current.CancellationToken));
        Assert.DoesNotContain(token, lector.GetString(0), StringComparison.Ordinal);
        Assert.DoesNotContain("Rosa", lector.GetString(1), StringComparison.Ordinal);
        Assert.DoesNotContain("ejemplo.pe", lector.GetString(2), StringComparison.Ordinal);
    }

    // ---------- códigos ----------

    [Fact]
    public async Task Informar_el_dni_envia_solo_un_codigo_al_correo_de_la_invitacion_y_ningun_SMS()
    {
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.AdministradorDeInstitucion, "Rosa Quispe", Correo);

        var respuesta = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/codigos", Subdominio, new { token, dni = "45678912" });

        Assert.Equal(HttpStatusCode.Accepted, respuesta.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal(45, cuerpo.GetProperty("reenviarEnSegundos").GetInt32());
        Assert.False(cuerpo.TryGetProperty("celularEnmascarado", out _));

        var codigoCorreo = await _escenario.UltimoCodigoAsync(CanalDeMensaje.Correo);
        Assert.Matches("^[0-9]{6}$", codigoCorreo);
        Assert.Contains(_escenario.Buzon.Mensajes, m => m.Canal == CanalDeMensaje.Correo && m.Destinatario == Correo);
        Assert.DoesNotContain(_escenario.Buzon.Mensajes, m => m.Canal == CanalDeMensaje.Sms);
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM codigos_verificacion WHERE canal = 'sms'"));
        // El código no queda en claro en la base.
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM codigos_verificacion WHERE codigo_hash = '{codigoCorreo}'"));
    }

    [Fact]
    public async Task Pedir_los_codigos_con_un_celular_responde_422_validacion_sin_enviar_nada()
    {
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.Director, "Rosa Quispe", Correo);

        var respuesta = await _escenario.PedirAsync(
            HttpMethod.Post, "/invitaciones/codigos", Subdominio, new { token, dni = "45678912", celular = "987654321" });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("validacion", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString());
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM codigos_verificacion"));
    }

    [Fact]
    public async Task Pedir_otro_envio_antes_de_45_segundos_responde_429_y_pasado_el_tiempo_invalida_el_codigo_anterior()
    {
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.AdministradorDeInstitucion, "Rosa Quispe", Correo);
        var solicitud = new { token, dni = "45678912" };
        await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/codigos", Subdominio, solicitud);
        var primero = await _escenario.UltimoCodigoAsync(CanalDeMensaje.Correo);

        _escenario.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var muyPronto = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/codigos", Subdominio, solicitud);
        Assert.Equal(HttpStatusCode.TooManyRequests, muyPronto.StatusCode);
        Assert.Equal("demasiadas_solicitudes", (await EscenarioDeInvitaciones.JsonAsync(muyPronto)).GetProperty("codigo").GetString());

        _escenario.Reloj.Avanzar(TimeSpan.FromSeconds(15));
        Assert.Equal(HttpStatusCode.Accepted, (await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/codigos", Subdominio, solicitud)).StatusCode);
        var segundo = await _escenario.UltimoCodigoAsync(CanalDeMensaje.Correo);

        // Con el código viejo la activación falla; con el nuevo no (se prueba en la activación).
        if (primero != segundo)
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Activar(token, primero)).StatusCode);
        }
    }

    [Fact]
    public async Task Un_dni_que_ya_tiene_cuenta_en_la_institucion_responde_409_y_no_envia_codigos()
    {
        await _escenario.CrearUsuarioAsync(_escenario.InstitucionA, "45678912", "otra.persona@ejemplo.pe");
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.Director, "Rosa Quispe", Correo);

        var respuesta = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/codigos", Subdominio, new { token, dni = "45678912" });

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("dni_ya_registrado", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString());
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM codigos_verificacion"));
    }

    [Theory]
    [InlineData("1234567")]
    [InlineData("4567891a")]
    public async Task Un_dni_invalido_responde_422(string dni)
    {
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.Director, "Rosa Quispe", Correo);

        var respuesta = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/codigos", Subdominio, new { token, dni });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("validacion", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString());
    }

    [Fact]
    public async Task Superado_el_limite_de_solicitudes_de_codigos_responde_429_con_Retry_After()
    {
        await _escenario.DisposeAsync();
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, c => c["Limites:CodigosPorMinuto"] = "1");
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.Director, "Rosa Quispe", Correo);
        var solicitud = new { token, dni = "45678912" };

        await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/codigos", Subdominio, solicitud);
        var segunda = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/codigos", Subdominio, solicitud);

        Assert.Equal(HttpStatusCode.TooManyRequests, segunda.StatusCode);
        Assert.True(segunda.Headers.Contains("Retry-After"));
    }

    // ---------- activación ----------

    [Fact]
    public async Task Activar_una_persona_sin_cuenta_crea_la_cuenta_sin_celular_verifica_el_correo_y_exige_configurar_el_segundo_factor()
    {
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.AdministradorDeInstitucion, "Rosa Quispe Mamani", Correo);
        var codigoCorreo = await CodigoAsync(token);

        var respuesta = await Activar(token, codigoCorreo);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("pendiente_configurar_segundo_factor", cuerpo.GetProperty("estado").GetString());
        Assert.Equal("administrador_institucion", cuerpo.GetProperty("roles")[0].GetString());
        var cookie = EscenarioDeInvitaciones.CookieDe(respuesta);

        Assert.Equal(1, await _escenario.ContarAsync(
            "SELECT count(*) FROM usuarios WHERE correo_verificado AND celular IS NULL AND NOT celular_verificado AND NOT segundo_factor_activo AND NOT es_superadministrador AND hash_contrasena IS NOT NULL"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM invitaciones WHERE usada_en IS NOT NULL AND usuario_id IS NOT NULL"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM auditoria WHERE accion = 'personal.invitacion_activada' AND resultado = 'exito'"));

        // La sesión solo permite configurar el segundo factor.
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(HttpMethod.Post, "/cuenta/segundo-factor", Subdominio, null, cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _escenario.PedirAsync(HttpMethod.Post, "/auth/segundo-factor", Subdominio, new { codigo = "123456" }, cookie)).StatusCode);

        // Al iniciar sesión después, conserva el rol de la invitación y el segundo factor sigue siendo obligatorio.
        var inicio = await _escenario.PedirAsync(HttpMethod.Post, "/auth/iniciar-sesion", Subdominio, new { dni = "45678912", contrasena = EscenarioDeInvitaciones.Contrasena });
        var sesion = await EscenarioDeInvitaciones.JsonAsync(inicio);
        Assert.Equal("pendiente_configurar_segundo_factor", sesion.GetProperty("estado").GetString());
        Assert.Equal("administrador_institucion", sesion.GetProperty("roles")[0].GetString());
    }

    [Fact]
    public async Task La_invitacion_es_de_un_solo_uso()
    {
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.Director, "Rosa Quispe", Correo);
        var codigoCorreo = await CodigoAsync(token);
        Assert.Equal(HttpStatusCode.Created, (await Activar(token, codigoCorreo)).StatusCode);

        var otraVez = await Activar(token, codigoCorreo);
        var consulta = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/consultar", Subdominio, new { token });

        Assert.Equal(HttpStatusCode.NotFound, otraVez.StatusCode);
        Assert.Equal("invitacion_invalida", (await EscenarioDeInvitaciones.JsonAsync(otraVez)).GetProperty("codigo").GetString());
        Assert.Equal(HttpStatusCode.NotFound, consulta.StatusCode);
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM usuarios WHERE dni_idx <> 'dni-creador'"));
    }

    [Fact]
    public async Task Con_un_codigo_incorrecto_la_activacion_falla_no_consume_la_invitacion_y_a_los_5_intentos_se_agota()
    {
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.Director, "Rosa Quispe", Correo);
        var codigoCorreo = await CodigoAsync(token);
        var incorrecto = codigoCorreo == "000000" ? "000001" : "000000";

        for (var intento = 1; intento <= 4; intento++)
        {
            var fallo = await Activar(token, incorrecto);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, fallo.StatusCode);
            Assert.Equal("codigo_invalido", (await EscenarioDeInvitaciones.JsonAsync(fallo)).GetProperty("codigo").GetString());
        }

        var agotado = await Activar(token, incorrecto);
        Assert.Equal("intentos_agotados", (await EscenarioDeInvitaciones.JsonAsync(agotado)).GetProperty("codigo").GetString());
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM invitaciones WHERE usada_en IS NOT NULL"));
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM usuarios WHERE dni_idx <> 'dni-creador'"));
    }

    [Fact]
    public async Task Una_contrasena_debil_se_rechaza_sin_consumir_la_invitacion()
    {
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.Director, "Rosa Quispe", Correo);
        var codigoCorreo = await CodigoAsync(token);

        var respuesta = await Activar(token, codigoCorreo, contrasena: "corta");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM invitaciones WHERE usada_en IS NOT NULL"));
    }

    [Theory]
    [InlineData("celular")]
    [InlineData("codigoCelular")]
    public async Task Activar_con_un_celular_o_un_codigo_del_celular_responde_422_validacion_sin_consumir_la_invitacion(string propiedad)
    {
        // T472 (enmienda 30): el personal ya no informa un celular; el dato no se ignora en silencio.
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.Director, "Rosa Quispe", Correo);
        var codigoCorreo = await CodigoAsync(token);
        var cuerpo = new Dictionary<string, object?>
        {
            ["token"] = token, ["dni"] = "45678912", ["contrasena"] = EscenarioDeInvitaciones.Contrasena, ["codigoCorreo"] = codigoCorreo,
            [propiedad] = propiedad == "celular" ? "987654321" : "123456",
        };

        var respuesta = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", Subdominio, cuerpo);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("validacion", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString());
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM usuarios WHERE dni_idx <> 'dni-creador'"));
        Assert.Equal(HttpStatusCode.Created, (await Activar(token, codigoCorreo)).StatusCode);
    }

    [Fact]
    public async Task Si_el_correo_ya_tiene_cuenta_la_consulta_pide_sesion_y_la_activacion_sin_sesion_responde_401()
    {
        await _escenario.CrearUsuarioAsync(_escenario.InstitucionA, "40000001", Correo);
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.Director, "Rosa Quispe", Correo);

        var consulta = await EscenarioDeInvitaciones.JsonAsync(
            await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/consultar", Subdominio, new { token }));
        var activar = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", Subdominio, new { token });

        Assert.True(consulta.GetProperty("requiereSesion").GetBoolean());
        Assert.False(consulta.GetProperty("requiereDatosPersonales").GetBoolean());
        Assert.Equal(HttpStatusCode.Unauthorized, activar.StatusCode);
        Assert.Equal("no_autenticado", (await EscenarioDeInvitaciones.JsonAsync(activar)).GetProperty("codigo").GetString());
    }

    // ---------- Apoyo ----------

    /// <summary>Pide el código de la invitación (solo al correo, enmienda 30) y lo devuelve.</summary>
    private async Task<string> CodigoAsync(string token)
    {
        Assert.Equal(HttpStatusCode.Accepted, (await _escenario.PedirAsync(
            HttpMethod.Post, "/invitaciones/codigos", Subdominio, new { token, dni = "45678912" })).StatusCode);
        return await _escenario.UltimoCodigoAsync(CanalDeMensaje.Correo);
    }

    private Task<HttpResponseMessage> Activar(string token, string codigoCorreo, string contrasena = EscenarioDeInvitaciones.Contrasena)
        => _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", Subdominio, new
        {
            token, dni = "45678912", contrasena, codigoCorreo,
        });
}

/// <summary>T472 (enmienda 30): con el canal SMS encendido la invitación tampoco pide ni envía un código por SMS.</summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class InvitacionConElCanalSmsEncendidoTests(AccesorioPostgres postgres)
{
    [Fact]
    public async Task Con_el_canal_SMS_encendido_la_invitacion_envia_solo_el_codigo_del_correo_y_se_activa_con_el()
    {
        await using var escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, ajustes: c => c["Mensajeria:CanalSms"] = "Encendido");
        var token = await escenario.CrearInvitacionAsync(escenario.InstitucionA, Roles.Director, "Rosa Quispe", "rosa.quispe@ejemplo.pe");

        Assert.Equal(HttpStatusCode.Accepted, (await escenario.PedirAsync(
            HttpMethod.Post, "/invitaciones/codigos", "invita-a", new { token, dni = "45678912" })).StatusCode);
        var codigoCorreo = await escenario.UltimoCodigoAsync(CanalDeMensaje.Correo);
        var activar = await escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", "invita-a", new
        {
            token, dni = "45678912", contrasena = EscenarioDeInvitaciones.Contrasena, codigoCorreo,
        });

        Assert.Equal(HttpStatusCode.Created, activar.StatusCode);
        Assert.DoesNotContain(escenario.Buzon.Mensajes, m => m.Canal == CanalDeMensaje.Sms);
        Assert.Equal(1, await escenario.ContarAsync("SELECT count(*) FROM usuarios WHERE celular IS NULL AND NOT celular_verificado AND hash_contrasena IS NOT NULL"));
    }
}
