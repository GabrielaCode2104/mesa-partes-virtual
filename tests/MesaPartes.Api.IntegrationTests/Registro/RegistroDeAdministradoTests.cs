using System.Net;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Mensajeria;
using static MesaPartes.Api.IntegrationTests.Registro.ApoyoDeRegistro;

namespace MesaPartes.Api.IntegrationTests.Registro;

/// <summary>
/// T091 (FR-007, FR-009, FR-012, FR-013, FR-015; escenarios 1, 2, 3 y 6) con la API real y PostgreSQL real: envío de códigos a correo y
/// SMS, verificación de ambos en una sola solicitud, rechazo sin una aceptación, y códigos vencidos o incorrectos con reenvío por
/// canal sin repetir los datos. En desarrollo los códigos llegan al buzón de <c>/dev/mensajes</c>. Fallan hasta que T097 cree los
/// controladores.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class RegistroDeAdministradoTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync() => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    // ---------- textos legales ----------

    [Fact]
    public async Task Los_textos_legales_vigentes_son_tres_y_son_publicos()
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, "/textos-legales", Subdominio);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var textos = (await EscenarioDeInvitaciones.JsonAsync(respuesta)).EnumerateArray().ToList();
        Assert.Equal(["datos_personales", "declaracion_jurada", "terminos_notificacion"], textos.Select(t => t.GetProperty("tipo").GetString()).Order());
        Assert.All(textos, t =>
        {
            Assert.Equal(1, t.GetProperty("version").GetInt32());
            Assert.False(string.IsNullOrWhiteSpace(t.GetProperty("titulo").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(t.GetProperty("contenido").GetString()));
        });
    }

    // ---------- escenario 1: envío de códigos ----------

    [Fact]
    public async Task Iniciar_el_registro_envia_un_codigo_por_correo_y_otro_por_SMS_y_no_crea_la_cuenta_todavia()
    {
        var respuesta = await _escenario.IniciarAsync();

        Assert.Equal(HttpStatusCode.Accepted, respuesta.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.NotEqual(Guid.Empty, cuerpo.GetProperty("registroId").GetGuid());
        Assert.StartsWith("m", cuerpo.GetProperty("correoEnmascarado").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain("maria.quispe", cuerpo.GetProperty("correoEnmascarado").GetString(), StringComparison.Ordinal);
        Assert.EndsWith("321", cuerpo.GetProperty("celularEnmascarado").GetString(), StringComparison.Ordinal);
        Assert.True(cuerpo.GetProperty("reenviarEnSegundos").GetInt32() > 0);

        var (correo, celular) = await _escenario.CodigosAsync();
        Assert.Matches("^[0-9]{6}$", correo);
        Assert.Matches("^[0-9]{6}$", celular);
        Assert.Contains(_escenario.Buzon.Mensajes, m => m.Canal == CanalDeMensaje.Correo && m.Destinatario == "maria.quispe@gmail.com");
        Assert.Contains(_escenario.Buzon.Mensajes, m => m.Canal == CanalDeMensaje.Sms && m.Destinatario == "987654321");
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM registros_pendientes"));
        // La cuenta no existe todavía: el único usuario de la institución es el que siembra el escenario (sin contraseña).
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM usuarios WHERE institucion_id IS NOT NULL AND hash_contrasena IS NOT NULL"));
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM casillas"));
    }

    [Fact]
    public async Task El_registro_pendiente_guarda_los_datos_cifrados_y_la_contrasena_solo_como_hash()
    {
        await _escenario.IniciarAsync();

        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM registros_pendientes WHERE encode(datos, 'escape') LIKE '%45879123%' OR encode(datos, 'escape') LIKE '%maria.quispe%'"));
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM registros_pendientes WHERE contrasena_hash LIKE '%{EscenarioDeInvitaciones.Contrasena}%'"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM registros_pendientes WHERE length(contrasena_hash) > 30 AND expira_en > creado_en + interval '59 minutes' AND expira_en <= creado_en + interval '1 hour'"));
    }

    // ---------- escenario 2: verificación en una sola solicitud ----------

    [Fact]
    public async Task Verificar_ambos_codigos_crea_la_cuenta_la_casilla_y_las_tres_aceptaciones_y_abre_la_sesion()
    {
        var registro = await RegistroIdAsync(await _escenario.IniciarAsync());
        var (correo, celular) = await _escenario.CodigosAsync();

        var respuesta = await _escenario.VerificarAsync(registro, correo, celular);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var sesion = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("activa", sesion.GetProperty("estado").GetString());
        Assert.Equal("administrado", sesion.GetProperty("roles")[0].GetString());
        Assert.Contains(respuesta.Headers.GetValues("Set-Cookie"), c => c.StartsWith("__Host-mpv_sesion=", StringComparison.Ordinal) && c.Contains("httponly", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM usuarios WHERE correo_verificado AND celular_verificado AND NOT es_superadministrador AND NOT segundo_factor_activo AND hash_contrasena IS NOT NULL AND id NOT IN (SELECT creada_por FROM invitaciones)"));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM casillas WHERE institucion_id = '{_escenario.InstitucionA}' AND estado = 'activa'"));
        Assert.Equal(3, await _escenario.ContarAsync("SELECT count(*) FROM aceptaciones"));
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM registros_pendientes"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM auditoria WHERE accion = 'usuario.registrado'"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM auditoria WHERE accion = 'usuario.casilla_activada'"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM auditoria WHERE accion = 'usuario.aceptaciones_registradas'"));
    }

    [Fact]
    public async Task Despues_de_registrarse_la_persona_puede_iniciar_sesion_con_su_DNI_y_su_contrasena()
    {
        var registro = await RegistroIdAsync(await _escenario.IniciarAsync());
        var (correo, celular) = await _escenario.CodigosAsync();
        Assert.Equal(HttpStatusCode.Created, (await _escenario.VerificarAsync(registro, correo, celular)).StatusCode);

        var inicio = await _escenario.PedirAsync(HttpMethod.Post, "/auth/iniciar-sesion", Subdominio, new { dni = "45879123", contrasena = EscenarioDeInvitaciones.Contrasena });

        Assert.Equal(HttpStatusCode.OK, inicio.StatusCode);
        Assert.Equal("activa", (await EscenarioDeInvitaciones.JsonAsync(inicio)).GetProperty("estado").GetString());
    }

    // ---------- escenario 3: aceptaciones ----------

    [Fact]
    public async Task Sin_una_de_las_tres_aceptaciones_no_se_crea_nada_ni_se_envian_codigos()
    {
        var cuerpo = await _escenario.CuerpoAsync();
        ((Dictionary<string, object?>)cuerpo["aceptaciones"]!)["declaracionJuradaId"] = null;

        var respuesta = await _escenario.PedirAsync(HttpMethod.Post, "/registro", Subdominio, cuerpo);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        var problema = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("aceptacion_requerida", problema.GetProperty("codigo").GetString());
        Assert.Contains("declaración jurada", problema.GetProperty("title").GetString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM registros_pendientes"));
        Assert.DoesNotContain(_escenario.Buzon.Mensajes, m => m.Destinatario == "maria.quispe@gmail.com");
    }

    [Fact]
    public async Task Aceptar_una_version_que_no_es_la_vigente_equivale_a_no_haber_aceptado()
    {
        var cuerpo = await _escenario.CuerpoAsync(terminos: Guid.CreateVersion7());

        var respuesta = await _escenario.PedirAsync(HttpMethod.Post, "/registro", Subdominio, cuerpo);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("aceptacion_requerida", await CodigoDelProblemaAsync(respuesta));
    }

    [Theory]
    [InlineData("dni", "4587912")]
    [InlineData("celular", "812345678")]
    [InlineData("correo", "sin-arroba")]
    [InlineData("nombres", "Al")]
    public async Task Los_datos_con_formato_invalido_se_rechazan_sin_enviar_codigos(string campo, string valor)
    {
        var cuerpo = await _escenario.CuerpoAsync();
        cuerpo[campo] = valor;

        var respuesta = await _escenario.PedirAsync(HttpMethod.Post, "/registro", Subdominio, cuerpo);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("validacion", await CodigoDelProblemaAsync(respuesta));
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM registros_pendientes"));
    }

    [Fact]
    public async Task Una_contrasena_insegura_se_rechaza()
    {
        var cuerpo = await _escenario.CuerpoAsync(new Datos(Contrasena: "contrasena123"));

        var respuesta = await _escenario.PedirAsync(HttpMethod.Post, "/registro", Subdominio, cuerpo);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("contrasena_insegura", await CodigoDelProblemaAsync(respuesta));
    }

    // ---------- escenario 6: códigos incorrectos o vencidos ----------

    [Fact]
    public async Task Un_codigo_incorrecto_se_rechaza_sin_crear_la_cuenta_y_sin_repetir_los_datos()
    {
        var registro = await RegistroIdAsync(await _escenario.IniciarAsync());
        var (correo, celular) = await _escenario.CodigosAsync();
        var incorrecto = correo == "000000" ? "000001" : "000000";

        var respuesta = await _escenario.VerificarAsync(registro, incorrecto, celular);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("codigo_invalido", await CodigoDelProblemaAsync(respuesta));
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM casillas"));

        // Los datos siguen guardados: con los códigos correctos se completa el mismo registro.
        Assert.Equal(HttpStatusCode.Created, (await _escenario.VerificarAsync(registro, correo, celular)).StatusCode);
    }

    [Fact]
    public async Task Un_codigo_vencido_se_rechaza()
    {
        var registro = await RegistroIdAsync(await _escenario.IniciarAsync());
        var (correo, celular) = await _escenario.CodigosAsync();
        _escenario.Reloj.Avanzar(TimeSpan.FromMinutes(11));

        var respuesta = await _escenario.VerificarAsync(registro, correo, celular);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("codigo_vencido", await CodigoDelProblemaAsync(respuesta));
    }

    [Fact]
    public async Task Tras_cinco_intentos_fallidos_el_codigo_se_agota()
    {
        var registro = await RegistroIdAsync(await _escenario.IniciarAsync());
        var (correo, celular) = await _escenario.CodigosAsync();
        var incorrecto = correo == "000000" ? "000001" : "000000";

        for (var i = 0; i < 5; i++)
        {
            await _escenario.VerificarAsync(registro, incorrecto, celular);
        }

        var respuesta = await _escenario.VerificarAsync(registro, correo, celular);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("intentos_agotados", await CodigoDelProblemaAsync(respuesta));
    }

    [Fact]
    public async Task Reenviar_el_codigo_de_un_canal_invalida_el_anterior_y_respeta_la_espera_minima()
    {
        var registro = await RegistroIdAsync(await _escenario.IniciarAsync());
        var (correoViejo, celular) = await _escenario.CodigosAsync();

        var pronto = await _escenario.PedirAsync(HttpMethod.Post, $"/registro/{registro}/reenviar", Subdominio, new { canal = "correo" });
        Assert.Equal(HttpStatusCode.TooManyRequests, pronto.StatusCode);

        _escenario.Reloj.Avanzar(TimeSpan.FromSeconds(46));
        var reenvio = await _escenario.PedirAsync(HttpMethod.Post, $"/registro/{registro}/reenviar", Subdominio, new { canal = "correo" });
        Assert.Equal(HttpStatusCode.Accepted, reenvio.StatusCode);
        Assert.True((await EscenarioDeInvitaciones.JsonAsync(reenvio)).GetProperty("reenviarEnSegundos").GetInt32() > 0);
        var correoNuevo = await _escenario.UltimoCodigoAsync(CanalDeMensaje.Correo);

        var conElViejo = await _escenario.VerificarAsync(registro, correoViejo, celular);
        if (correoViejo != correoNuevo)
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, conElViejo.StatusCode);
        }

        var conElNuevo = await _escenario.VerificarAsync(registro, correoNuevo, celular);
        Assert.Equal(HttpStatusCode.Created, conElNuevo.StatusCode);
    }

    [Fact]
    public async Task Un_registro_inexistente_responde_como_codigo_invalido_sin_revelar_nada()
    {
        var respuesta = await _escenario.VerificarAsync(Guid.CreateVersion7(), "123456", "654321");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("codigo_invalido", await CodigoDelProblemaAsync(respuesta));
    }

    [Fact]
    public async Task Un_registro_ya_verificado_no_se_verifica_dos_veces_y_responde_422_no_404()
    {
        var registro = await RegistroIdAsync(await _escenario.IniciarAsync());
        var (correo, celular) = await _escenario.CodigosAsync();
        Assert.Equal(HttpStatusCode.Created, (await _escenario.VerificarAsync(registro, correo, celular)).StatusCode);

        var otraVez = await _escenario.VerificarAsync(registro, correo, celular);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, otraVez.StatusCode);
        Assert.Equal("codigo_invalido", await CodigoDelProblemaAsync(otraVez));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM casillas"));
    }

    [Fact]
    public async Task Reenviar_a_un_registro_desconocido_responde_422_y_un_canal_invalido_tambien()
    {
        var desconocido = await _escenario.PedirAsync(HttpMethod.Post, $"/registro/{Guid.CreateVersion7()}/reenviar", Subdominio, new { canal = "correo" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, desconocido.StatusCode);
        Assert.Equal("codigo_invalido", await CodigoDelProblemaAsync(desconocido));

        var registro = await RegistroIdAsync(await _escenario.IniciarAsync());
        var canal = await _escenario.PedirAsync(HttpMethod.Post, $"/registro/{registro}/reenviar", Subdominio, new { canal = "paloma" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, canal.StatusCode);
        Assert.Equal("validacion", await CodigoDelProblemaAsync(canal));
    }

    [Fact]
    public async Task Un_registro_pendiente_vencido_ya_no_se_puede_verificar()
    {
        var registro = await RegistroIdAsync(await _escenario.IniciarAsync());
        var (correo, celular) = await _escenario.CodigosAsync();
        _escenario.Reloj.Avanzar(TimeSpan.FromMinutes(61));

        var respuesta = await _escenario.VerificarAsync(registro, correo, celular);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM casillas"));
    }
}
