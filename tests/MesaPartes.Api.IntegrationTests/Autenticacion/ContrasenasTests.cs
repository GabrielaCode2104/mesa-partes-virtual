using System.Net;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Api.IntegrationTests.Autenticacion;

/// <summary>
/// T109 (FR-018, FR-019, FR-020, FR-045): escenarios 1, 2, 3, 6, 17 y 18 de la historia 4 con la API real y PostgreSQL real:
/// inicio de sesión, bloqueo con orientación, recuperación de contraseña con respuesta idéntica exista o no el correo, cambio de
/// contraseña con cierre de las demás sesiones y aviso por correo, rechazo con datos incorrectos y <c>GET /cuenta</c>.
/// Fallan hasta que T111 y T112 implementen lo que falta.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class ContrasenasTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Contrasena = EscenarioDeInvitaciones.Contrasena;
    private const string ContrasenaNueva = "otra-frase-larga-de-prueba-2027";
    private const string Dni = "45678912";
    private const string Correo = "rosa.quispe@ejemplo.pe";

    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync()
        => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    // ---------- escenario 1: inicio de sesión y GET /cuenta ----------

    [Fact]
    public async Task Una_cuenta_activa_inicia_sesion_y_accede_a_su_cuenta_con_los_datos_de_contacto_enmascarados()
    {
        var creada = await _escenario.CrearCuentaAsync(Dni, Correo);

        var cookie = await _escenario.SesionActivaAsync(creada);

        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, "/cuenta", ApoyoDeAcceso.SubdominioA, null, cookie);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var cuenta = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("Rosa Quispe", cuenta.GetProperty("nombres").GetString());
        Assert.EndsWith("8912", cuenta.GetProperty("dniEnmascarado").GetString(), StringComparison.Ordinal);
        Assert.NotEqual(Dni, cuenta.GetProperty("dniEnmascarado").GetString());
        Assert.Equal("r********@ejemplo.pe", cuenta.GetProperty("correoEnmascarado").GetString());
        Assert.EndsWith("321", cuenta.GetProperty("celularEnmascarado").GetString(), StringComparison.Ordinal);
        Assert.False(cuenta.GetProperty("segundoFactorActivo").GetBoolean());
        Assert.False(cuenta.GetProperty("segundoFactorObligatorio").GetBoolean());
        Assert.True(cuenta.GetProperty("correoVerificado").GetBoolean());
        Assert.Equal(Roles.Administrado, cuenta.GetProperty("roles")[0].GetString());
        var texto = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(Dni, texto, StringComparison.Ordinal);
        Assert.DoesNotContain(Correo, texto, StringComparison.Ordinal);
        Assert.DoesNotContain("987654321", texto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sin_sesion_la_cuenta_responde_401()
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, "/cuenta", ApoyoDeAcceso.SubdominioA);

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task La_cuenta_indica_el_segundo_factor_activo_y_que_es_obligatorio_para_el_personal()
    {
        var personal = await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);
        var cookie = await _escenario.SesionActivaAsync(personal);

        var cuenta = await EscenarioDeInvitaciones.JsonAsync(
            await _escenario.PedirAsync(HttpMethod.Get, "/cuenta", ApoyoDeAcceso.SubdominioA, null, cookie));

        Assert.True(cuenta.GetProperty("segundoFactorActivo").GetBoolean());
        Assert.True(cuenta.GetProperty("segundoFactorObligatorio").GetBoolean());
        Assert.Equal(Roles.MesaDePartes, cuenta.GetProperty("roles")[0].GetString());
    }

    // ---------- T168 (P080): el área de la persona en su cuenta ----------

    [Fact]
    public async Task La_cuenta_de_un_responsable_de_area_informa_el_nombre_de_su_area()
    {
        var personal = await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true, rolDePersonal: Roles.ResponsableDeArea);
        var cookie = await _escenario.SesionActivaAsync(personal);

        var cuenta = await EscenarioDeInvitaciones.JsonAsync(
            await _escenario.PedirAsync(HttpMethod.Get, "/cuenta", ApoyoDeAcceso.SubdominioA, null, cookie));

        Assert.Equal($"Área de {Dni}", cuenta.GetProperty("areaNombre").GetString());
    }

    [Fact]
    public async Task La_cuenta_de_personal_sin_area_y_la_de_un_administrado_no_traen_area()
    {
        var sinArea = await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);
        var cookieDelPersonal = await _escenario.SesionActivaAsync(sinArea);
        var administrado = await _escenario.CrearCuentaAsync("45678123", "otra.persona@ejemplo.pe");
        var cookieDelAdministrado = await _escenario.SesionActivaAsync(administrado);

        var delPersonal = await EscenarioDeInvitaciones.JsonAsync(
            await _escenario.PedirAsync(HttpMethod.Get, "/cuenta", ApoyoDeAcceso.SubdominioA, null, cookieDelPersonal));
        var delAdministrado = await EscenarioDeInvitaciones.JsonAsync(
            await _escenario.PedirAsync(HttpMethod.Get, "/cuenta", ApoyoDeAcceso.SubdominioA, null, cookieDelAdministrado));

        Assert.True(!delPersonal.TryGetProperty("areaNombre", out var a) || a.ValueKind == System.Text.Json.JsonValueKind.Null);
        Assert.True(!delAdministrado.TryGetProperty("areaNombre", out var b) || b.ValueKind == System.Text.Json.JsonValueKind.Null);
    }

    // ---------- T175 (P081): la cuenta informa si tiene una casilla activa ----------

    [Theory]
    [InlineData("activa", true)]
    [InlineData("cerrada", false)]
    [InlineData(null, false)]
    public async Task La_cuenta_informa_si_tiene_una_casilla_activa(string? estadoDeLaCasilla, bool esperado)
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);
        if (estadoDeLaCasilla is not null)
        {
            await _escenario.EjecutarComoPropietarioAsync(
                $"INSERT INTO casillas (id, institucion_id, usuario_id, estado, activada_en) VALUES ('{Guid.CreateVersion7()}', '{_escenario.InstitucionA}', '{cuenta.Id}', '{estadoDeLaCasilla}', now());");
        }

        var cookie = await _escenario.SesionActivaAsync(cuenta);
        var respuesta = await EscenarioDeInvitaciones.JsonAsync(
            await _escenario.PedirAsync(HttpMethod.Get, "/cuenta", ApoyoDeAcceso.SubdominioA, null, cookie));

        Assert.Equal(esperado, respuesta.GetProperty("tieneCasilla").GetBoolean());
    }

    // ---------- escenario 6: bloqueo ----------

    [Fact]
    public async Task Tras_5_intentos_fallidos_la_cuenta_se_bloquea_con_423_y_el_mensaje_orienta_a_recuperar_el_acceso()
    {
        await _escenario.CrearCuentaAsync(Dni, Correo);
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni, "otra-frase-incorrecta")).StatusCode);
        }

        var bloqueada = await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni);

        Assert.Equal((HttpStatusCode)423, bloqueada.StatusCode);
        Assert.Equal("cuenta_bloqueada", await bloqueada.CodigoDelProblemaAsync());
        var mensaje = await bloqueada.TituloDelProblemaAsync();
        Assert.Contains("15 minutos", mensaje, StringComparison.Ordinal);
        Assert.Contains("¿Olvidó su contraseña?", mensaje, StringComparison.Ordinal);
        Assert.True(await _escenario.EventosDeAuditoriaAsync("sesion.bloqueo") >= 1);
    }

    // ---------- escenarios 2 y 3: recuperación ----------

    [Fact]
    public async Task Un_correo_registrado_recibe_el_enlace_y_uno_inexistente_recibe_la_misma_respuesta_sin_ningun_mensaje()
    {
        await _escenario.CrearCuentaAsync(Dni, Correo);

        var existente = await _escenario.PedirAsync(HttpMethod.Post, "/auth/contrasena/olvide", ApoyoDeAcceso.SubdominioA, new { correo = Correo });
        var inexistente = await _escenario.PedirAsync(HttpMethod.Post, "/auth/contrasena/olvide", ApoyoDeAcceso.SubdominioA, new { correo = "nadie@ejemplo.pe" });

        Assert.Equal(HttpStatusCode.Accepted, existente.StatusCode);
        Assert.Equal(existente.StatusCode, inexistente.StatusCode);
        Assert.Equal(
            await existente.Content.ReadAsStringAsync(TestContext.Current.CancellationToken),
            await inexistente.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(existente.Content.Headers.ContentType?.ToString(), inexistente.Content.Headers.ContentType?.ToString());

        var recibidos = await _escenario.CorreosAAsync(Correo);
        var enlace = Assert.Single(recibidos);
        Assert.Contains("/restablecer-contrasena#token=", enlace, StringComparison.Ordinal);
        Assert.Contains("invita-a.", enlace, StringComparison.Ordinal);
        Assert.Empty(await _escenario.CorreosAAsync("nadie@ejemplo.pe"));
    }

    [Fact]
    public async Task Una_cuenta_dada_de_baja_recibe_la_misma_respuesta_y_ningun_mensaje()
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo);
        await _escenario.EjecutarComoPropietarioAsync($"UPDATE usuarios SET estado = 'de_baja' WHERE id = '{cuenta.Id}'");

        var respuesta = await _escenario.PedirAsync(HttpMethod.Post, "/auth/contrasena/olvide", ApoyoDeAcceso.SubdominioA, new { correo = Correo });

        Assert.Equal(HttpStatusCode.Accepted, respuesta.StatusCode);
        Assert.Empty(await _escenario.CorreosAAsync(Correo));
    }

    [Fact]
    public async Task Con_el_enlace_se_crea_una_contrasena_nueva_la_anterior_deja_de_funcionar_y_se_cierran_las_sesiones_abiertas()
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo);
        var sesionAbierta = await _escenario.SesionActivaAsync(cuenta);
        await SolicitarEnlaceAsync();
        var token = await _escenario.TokenDeRestablecimientoAsync(Correo);

        var restablecer = await _escenario.PedirAsync(
            HttpMethod.Post, "/auth/contrasena/restablecer", ApoyoDeAcceso.SubdominioA, new { token, contrasenaNueva = ContrasenaNueva });

        Assert.Equal(HttpStatusCode.NoContent, restablecer.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni, Contrasena)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni, ContrasenaNueva)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await _escenario.EstadoDeLaSesionAsync(ApoyoDeAcceso.SubdominioA, sesionAbierta));
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("contrasena.restablecida"));
    }

    [Fact]
    public async Task El_enlace_es_de_un_solo_uso()
    {
        await _escenario.CrearCuentaAsync(Dni, Correo);
        await SolicitarEnlaceAsync();
        var token = await _escenario.TokenDeRestablecimientoAsync(Correo);
        Assert.Equal(HttpStatusCode.NoContent, (await RestablecerAsync(token, ContrasenaNueva)).StatusCode);

        var segundo = await RestablecerAsync(token, "una-tercera-frase-larga-2028");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, segundo.StatusCode);
        Assert.Equal("token_invalido", await segundo.CodigoDelProblemaAsync());
        Assert.Equal(HttpStatusCode.OK, (await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni, ContrasenaNueva)).StatusCode);
    }

    [Fact]
    public async Task El_enlace_vale_30_minutos_y_vencido_se_rechaza()
    {
        await _escenario.CrearCuentaAsync(Dni, Correo);
        await SolicitarEnlaceAsync();
        var token = await _escenario.TokenDeRestablecimientoAsync(Correo);

        _escenario.Reloj.Avanzar(TimeSpan.FromMinutes(31));
        var vencido = await RestablecerAsync(token, ContrasenaNueva);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, vencido.StatusCode);
        Assert.Equal("token_invalido", await vencido.CodigoDelProblemaAsync());
        Assert.Equal(HttpStatusCode.OK, (await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni, Contrasena)).StatusCode);
    }

    [Fact]
    public async Task El_enlace_sigue_valiendo_a_los_29_minutos()
    {
        await _escenario.CrearCuentaAsync(Dni, Correo);
        await SolicitarEnlaceAsync();
        var token = await _escenario.TokenDeRestablecimientoAsync(Correo);

        _escenario.Reloj.Avanzar(TimeSpan.FromMinutes(29));

        Assert.Equal(HttpStatusCode.NoContent, (await RestablecerAsync(token, ContrasenaNueva)).StatusCode);
    }

    [Fact]
    public async Task Una_contrasena_insegura_se_rechaza_y_el_mismo_enlace_sirve_para_reintentar()
    {
        await _escenario.CrearCuentaAsync(Dni, Correo);
        await SolicitarEnlaceAsync();
        var token = await _escenario.TokenDeRestablecimientoAsync(Correo);

        var insegura = await RestablecerAsync(token, "corta");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, insegura.StatusCode);
        Assert.Equal("contrasena_insegura", await insegura.CodigoDelProblemaAsync());
        Assert.Equal(HttpStatusCode.OK, (await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni, Contrasena)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await RestablecerAsync(token, ContrasenaNueva)).StatusCode);
    }

    [Fact]
    public async Task Un_enlace_de_una_institucion_no_sirve_en_otra_y_uno_inventado_o_manipulado_se_rechaza()
    {
        await _escenario.CrearCuentaAsync(Dni, Correo);
        await SolicitarEnlaceAsync();
        var token = await _escenario.TokenDeRestablecimientoAsync(Correo);

        var enOtraInstitucion = await _escenario.PedirAsync(
            HttpMethod.Post, "/auth/contrasena/restablecer", ApoyoDeAcceso.SubdominioB, new { token, contrasenaNueva = ContrasenaNueva });
        var inventado = await RestablecerAsync("TOKEN-INVENTADO-QUE-NO-EXISTE-1234567890", ContrasenaNueva);
        var manipulado = await RestablecerAsync(token[..^4] + (token.EndsWith("AAAA", StringComparison.Ordinal) ? "BBBB" : "AAAA"), ContrasenaNueva);

        foreach (var respuesta in new[] { enOtraInstitucion, inventado, manipulado })
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
            Assert.Equal("token_invalido", await respuesta.CodigoDelProblemaAsync());
        }

        Assert.Equal(HttpStatusCode.OK, (await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni, Contrasena)).StatusCode);
    }

    [Fact]
    public async Task Restablecer_la_contrasena_levanta_el_bloqueo_por_intentos_fallidos()
    {
        await _escenario.CrearCuentaAsync(Dni, Correo);
        for (var i = 0; i < 5; i++)
        {
            await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni, "otra-frase-incorrecta");
        }

        Assert.Equal((HttpStatusCode)423, (await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni)).StatusCode);
        await SolicitarEnlaceAsync();
        var token = await _escenario.TokenDeRestablecimientoAsync(Correo);
        Assert.Equal(HttpStatusCode.NoContent, (await RestablecerAsync(token, ContrasenaNueva)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni, ContrasenaNueva)).StatusCode);
    }

    [Fact]
    public async Task Ni_el_enlace_ni_la_auditoria_de_la_recuperacion_llevan_el_dni_la_contrasena_ni_el_token()
    {
        await _escenario.CrearCuentaAsync(Dni, Correo);
        await SolicitarEnlaceAsync();
        var token = await _escenario.TokenDeRestablecimientoAsync(Correo);
        await RestablecerAsync(token, ContrasenaNueva);

        var correo = Assert.Single(await _escenario.CorreosAAsync(Correo));
        Assert.DoesNotContain(Dni, correo, StringComparison.Ordinal);
        Assert.DoesNotContain("Rosa", correo, StringComparison.Ordinal);
        await using var conexion = await _escenario.AbrirComoPropietarioAsync();
        await using var comando = new Npgsql.NpgsqlCommand("SELECT coalesce(string_agg(a::text, ' '), '') FROM auditoria a", conexion);
        var filas = (string)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
        Assert.DoesNotContain(token, filas, StringComparison.Ordinal);
        Assert.DoesNotContain(ContrasenaNueva, filas, StringComparison.Ordinal);
        Assert.DoesNotContain(Dni, filas, StringComparison.Ordinal);
    }

    // ---------- escenario 17: cambio de contraseña ----------

    [Fact]
    public async Task Cambiar_la_contrasena_con_la_actual_y_un_codigo_valido_cierra_las_demas_sesiones_avisa_por_correo_y_audita()
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true);
        var actual = await _escenario.SesionActivaAsync(cuenta);
        var otra = await _escenario.SesionActivaAsync(cuenta);
        _escenario.Reloj.Avanzar(TimeSpan.FromSeconds(31));

        var cambio = await CambiarAsync(actual, Contrasena, ContrasenaNueva, _escenario.CodigoActual(cuenta));

        Assert.Equal(HttpStatusCode.NoContent, cambio.StatusCode);
        Assert.Equal(HttpStatusCode.OK, await _escenario.EstadoDeLaSesionAsync(ApoyoDeAcceso.SubdominioA, actual));
        Assert.Equal(HttpStatusCode.Unauthorized, await _escenario.EstadoDeLaSesionAsync(ApoyoDeAcceso.SubdominioA, otra));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni, Contrasena)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni, ContrasenaNueva)).StatusCode);
        var aviso = Assert.Single(await _escenario.CorreosAAsync(Correo));
        Assert.Contains("contraseña", aviso, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(ContrasenaNueva, aviso, StringComparison.Ordinal);
        Assert.DoesNotContain(Dni, aviso, StringComparison.Ordinal);
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("contrasena.cambiada"));
    }

    [Fact]
    public async Task Sin_segundo_factor_basta_la_contrasena_actual_para_cambiarla()
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo);
        var cookie = await _escenario.SesionActivaAsync(cuenta);

        var cambio = await CambiarAsync(cookie, Contrasena, ContrasenaNueva, null);

        Assert.Equal(HttpStatusCode.NoContent, cambio.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni, ContrasenaNueva)).StatusCode);
    }

    // ---------- escenario 18: rechazo ----------

    [Fact]
    public async Task Con_la_contrasena_actual_incorrecta_se_rechaza_sin_cambiar_nada_ni_cerrar_sesiones_ni_avisar()
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo);
        var actual = await _escenario.SesionActivaAsync(cuenta);
        var otra = await _escenario.SesionActivaAsync(cuenta);

        var cambio = await CambiarAsync(actual, "no-es-la-contrasena-actual", ContrasenaNueva, null);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, cambio.StatusCode);
        Assert.Equal("credenciales_invalidas", await cambio.CodigoDelProblemaAsync());
        await AfirmarQueNoCambioNadaAsync(actual, otra);
    }

    [Fact]
    public async Task Con_un_codigo_incorrecto_o_ausente_y_el_segundo_factor_activo_se_rechaza_sin_cambiar_nada()
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true);
        var actual = await _escenario.SesionActivaAsync(cuenta);
        var otra = await _escenario.SesionActivaAsync(cuenta);
        _escenario.Reloj.Avanzar(TimeSpan.FromSeconds(31));
        var correcto = _escenario.CodigoActual(cuenta);
        var incorrecto = correcto == "000000" ? "000001" : "000000";

        var conCodigoIncorrecto = await CambiarAsync(actual, Contrasena, ContrasenaNueva, incorrecto);
        var sinCodigo = await CambiarAsync(actual, Contrasena, ContrasenaNueva, null);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, conCodigoIncorrecto.StatusCode);
        Assert.Equal("codigo_invalido", await conCodigoIncorrecto.CodigoDelProblemaAsync());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinCodigo.StatusCode);
        Assert.Equal("codigo_invalido", await sinCodigo.CodigoDelProblemaAsync());
        await AfirmarQueNoCambioNadaAsync(actual, otra);
    }

    [Fact]
    public async Task Una_contrasena_nueva_insegura_se_rechaza_sin_cambiar_nada()
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo);
        var actual = await _escenario.SesionActivaAsync(cuenta);
        var otra = await _escenario.SesionActivaAsync(cuenta);

        var cambio = await CambiarAsync(actual, Contrasena, "corta", null);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, cambio.StatusCode);
        Assert.Equal("contrasena_insegura", await cambio.CodigoDelProblemaAsync());
        await AfirmarQueNoCambioNadaAsync(actual, otra);
    }

    [Fact]
    public async Task Cambiar_la_contrasena_exige_una_sesion_activa()
    {
        await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true);
        var inicio = await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni);
        var pendiente = EscenarioDeInvitaciones.CookieDe(inicio);

        var sinSesion = await _escenario.PedirAsync(HttpMethod.Put, "/cuenta/contrasena", ApoyoDeAcceso.SubdominioA,
            new { contrasenaActual = Contrasena, contrasenaNueva = ContrasenaNueva });
        var conSesionPendiente = await CambiarAsync(pendiente, Contrasena, ContrasenaNueva, null);

        Assert.Equal(HttpStatusCode.Unauthorized, sinSesion.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, conSesionPendiente.StatusCode);
    }

    // ---------- apoyo ----------

    private Task<HttpResponseMessage> SolicitarEnlaceAsync()
        => _escenario.PedirAsync(HttpMethod.Post, "/auth/contrasena/olvide", ApoyoDeAcceso.SubdominioA, new { correo = Correo });

    private Task<HttpResponseMessage> RestablecerAsync(string token, string contrasenaNueva)
        => _escenario.PedirAsync(HttpMethod.Post, "/auth/contrasena/restablecer", ApoyoDeAcceso.SubdominioA, new { token, contrasenaNueva });

    private Task<HttpResponseMessage> CambiarAsync(string cookie, string contrasenaActual, string contrasenaNueva, string? codigo)
        => _escenario.PedirAsync(
            HttpMethod.Put, "/cuenta/contrasena", ApoyoDeAcceso.SubdominioA,
            codigo is null
                ? new { contrasenaActual, contrasenaNueva }
                : (object)new { contrasenaActual, contrasenaNueva, codigoSegundoFactor = codigo },
            cookie);

    private async Task AfirmarQueNoCambioNadaAsync(string actual, string otra)
    {
        Assert.Equal(HttpStatusCode.OK, await _escenario.EstadoDeLaSesionAsync(ApoyoDeAcceso.SubdominioA, actual));
        Assert.Equal(HttpStatusCode.OK, await _escenario.EstadoDeLaSesionAsync(ApoyoDeAcceso.SubdominioA, otra));
        Assert.Empty(await _escenario.CorreosAAsync(Correo));
        Assert.Equal(0, await _escenario.EventosDeAuditoriaAsync("contrasena.cambiada"));
        var mismaContrasena = await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni, Contrasena);
        Assert.Equal(HttpStatusCode.OK, mismaContrasena.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni, ContrasenaNueva)).StatusCode);
    }
}
