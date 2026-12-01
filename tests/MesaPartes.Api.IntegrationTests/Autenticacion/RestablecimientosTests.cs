using System.Net;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Api.IntegrationTests.Autenticacion;

/// <summary>
/// T110 (FR-023, FR-040, SC-005) con la API real y PostgreSQL real: escenarios 8 y 9 de la historia 4. El administrador de la
/// institución restablece el segundo factor del personal y de un administrado que lo solicita (con referencia y auditoría), y el
/// superadministrador el del administrador de la institución sin acceder a datos de la institución. Fallan hasta que T114 los
/// implemente.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class RestablecimientosTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string DniAdministrador = "60000001";
    private const string DniObjetivo = "45678912";
    private const string DniSuper = "70000001";
    private const string Referencia = "SOL-2026-0042";

    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync()
        => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    // ---------- escenario 8: el administrador de la institución ----------

    [Fact]
    public async Task El_administrador_restablece_el_segundo_factor_del_personal_que_debe_configurarlo_en_su_siguiente_inicio_de_sesion()
    {
        var sesionAdministrador = await SesionDeAdministradorAsync();
        var personal = await _escenario.CrearCuentaAsync(DniObjetivo, "mesa@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);
        var sesionDelPersonal = await _escenario.SesionActivaAsync(personal);

        var restablecer = await RestablecerAsync(sesionAdministrador, personal.Id, new { referenciaSolicitud = Referencia });

        Assert.Equal(HttpStatusCode.NoContent, restablecer.StatusCode);
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM usuarios WHERE id = '{personal.Id}' AND segundo_factor_activo = true"));
        Assert.Equal(HttpStatusCode.Unauthorized, await _escenario.EstadoDeLaSesionAsync(ApoyoDeAcceso.SubdominioA, sesionDelPersonal));
        var inicio = await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, DniObjetivo);
        Assert.Equal("pendiente_configurar_segundo_factor", (await EscenarioDeInvitaciones.JsonAsync(inicio)).GetProperty("estado").GetString());
    }

    [Fact]
    public async Task El_restablecimiento_del_personal_queda_en_la_auditoria_con_la_referencia_y_sin_datos_personales()
    {
        var sesionAdministrador = await SesionDeAdministradorAsync();
        var personal = await _escenario.CrearCuentaAsync(DniObjetivo, "mesa@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.Director);

        await RestablecerAsync(sesionAdministrador, personal.Id, new { referenciaSolicitud = Referencia });

        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM auditoria WHERE accion = 'segundo_factor.restablecido_por_administrador' AND entidad_id = '{personal.Id}' AND motivo = '{Referencia}'"));
        await using var conexion = await _escenario.AbrirComoPropietarioAsync();
        await using var comando = new Npgsql.NpgsqlCommand("SELECT coalesce(string_agg(a::text, ' '), '') FROM auditoria a", conexion);
        var filas = (string)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
        Assert.DoesNotContain(DniObjetivo, filas, StringComparison.Ordinal);
        Assert.DoesNotContain("mesa@ejemplo.pe", filas, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Para_el_personal_la_referencia_es_opcional()
    {
        var sesionAdministrador = await SesionDeAdministradorAsync();
        var personal = await _escenario.CrearCuentaAsync(DniObjetivo, "mesa@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.ResponsableDeArea);

        var restablecer = await RestablecerAsync(sesionAdministrador, personal.Id, null);

        Assert.Equal(HttpStatusCode.NoContent, restablecer.StatusCode);
    }

    [Fact]
    public async Task Un_administrado_que_lo_solicita_recupera_el_acceso_con_la_referencia_y_decide_si_vuelve_a_activarlo()
    {
        var sesionAdministrador = await SesionDeAdministradorAsync();
        var administrado = await _escenario.CrearCuentaAsync(DniObjetivo, "ciudadano@ejemplo.pe", conSegundoFactor: true);

        var restablecer = await RestablecerAsync(sesionAdministrador, administrado.Id, new { referenciaSolicitud = Referencia });

        Assert.Equal(HttpStatusCode.NoContent, restablecer.StatusCode);
        var inicio = await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, DniObjetivo);
        Assert.Equal("activa", (await EscenarioDeInvitaciones.JsonAsync(inicio)).GetProperty("estado").GetString());
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("segundo_factor.restablecido_por_administrador"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Para_un_administrado_la_referencia_es_obligatoria_y_sin_ella_no_cambia_nada(bool enBlanco)
    {
        var sesionAdministrador = await SesionDeAdministradorAsync();
        var administrado = await _escenario.CrearCuentaAsync(DniObjetivo, "ciudadano@ejemplo.pe", conSegundoFactor: true);

        var restablecer = await RestablecerAsync(sesionAdministrador, administrado.Id, enBlanco ? new { referenciaSolicitud = "   " } : null);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, restablecer.StatusCode);
        Assert.Equal("validacion", await restablecer.CodigoDelProblemaAsync());
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM usuarios WHERE id = '{administrado.Id}' AND segundo_factor_activo = true"));
        Assert.Equal(0, await _escenario.EventosDeAuditoriaAsync("segundo_factor.restablecido_por_administrador"));
    }

    [Fact]
    public async Task No_aplica_al_administrador_de_la_institucion_ni_a_uno_mismo()
    {
        var propio = await _escenario.CrearCuentaAsync(
            DniAdministrador, "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        var sesionAdministrador = await _escenario.SesionActivaAsync(propio);
        var otroAdministrador = await _escenario.CrearCuentaAsync(
            DniObjetivo, "otro.admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);

        var aOtro = await RestablecerAsync(sesionAdministrador, otroAdministrador.Id, new { referenciaSolicitud = Referencia });
        var aSiMismo = await RestablecerAsync(sesionAdministrador, propio.Id, new { referenciaSolicitud = Referencia });

        foreach (var respuesta in new[] { aOtro, aSiMismo })
        {
            Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
            Assert.Equal("accion_no_permitida", await respuesta.CodigoDelProblemaAsync());
        }

        Assert.Equal(2, await _escenario.ContarAsync(
            $"SELECT count(*) FROM usuarios WHERE id IN ('{propio.Id}', '{otroAdministrador.Id}') AND segundo_factor_activo = true"));
        Assert.Equal(0, await _escenario.EventosDeAuditoriaAsync("segundo_factor.restablecido_por_administrador"));
    }

    [Fact]
    public async Task Una_cuenta_de_otra_institucion_o_inexistente_responde_404()
    {
        var sesionAdministrador = await SesionDeAdministradorAsync();
        var deOtraInstitucion = await _escenario.CrearCuentaAsync(
            DniObjetivo, "b@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes, institucion: _escenario.InstitucionB);

        var aOtraInstitucion = await RestablecerAsync(sesionAdministrador, deOtraInstitucion.Id, new { referenciaSolicitud = Referencia });
        var inexistente = await RestablecerAsync(sesionAdministrador, Guid.NewGuid(), new { referenciaSolicitud = Referencia });

        Assert.Equal(HttpStatusCode.NotFound, aOtraInstitucion.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM usuarios WHERE id = '{deOtraInstitucion.Id}' AND segundo_factor_activo = true"));
    }

    [Fact]
    public async Task Si_la_persona_no_tiene_segundo_factor_activo_se_rechaza()
    {
        var sesionAdministrador = await SesionDeAdministradorAsync();
        var sinSegundoFactor = await _escenario.CrearCuentaAsync(DniObjetivo, "mesa@ejemplo.pe", rolDePersonal: Roles.MesaDePartes);

        var restablecer = await RestablecerAsync(sesionAdministrador, sinSegundoFactor.Id, new { referenciaSolicitud = Referencia });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, restablecer.StatusCode);
        Assert.Equal("sin_segundo_factor", await restablecer.CodigoDelProblemaAsync());
        Assert.Equal(0, await _escenario.EventosDeAuditoriaAsync("segundo_factor.restablecido_por_administrador"));
    }

    [Theory]
    [InlineData(Roles.MesaDePartes)]
    [InlineData(Roles.ResponsableDeArea)]
    [InlineData(Roles.Director)]
    [InlineData(Roles.Administrado)]
    public async Task Solo_el_administrador_de_la_institucion_puede_restablecer(string rolDeQuienLlama)
    {
        var objetivo = await _escenario.CrearCuentaAsync(DniObjetivo, "mesa@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);
        var quienLlama = await _escenario.CrearCuentaAsync(
            "60000009", "llama@ejemplo.pe", conSegundoFactor: true, rolDePersonal: rolDeQuienLlama == Roles.Administrado ? null : rolDeQuienLlama);
        var cookie = await _escenario.SesionActivaAsync(quienLlama);

        var restablecer = await RestablecerAsync(cookie, objetivo.Id, new { referenciaSolicitud = Referencia });

        Assert.Equal(HttpStatusCode.Forbidden, restablecer.StatusCode);
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM usuarios WHERE id = '{objetivo.Id}' AND segundo_factor_activo = true"));
    }

    [Fact]
    public async Task Sin_sesion_activa_el_restablecimiento_responde_401_o_403()
    {
        var objetivo = await _escenario.CrearCuentaAsync(DniObjetivo, "mesa@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);
        var administrador = await _escenario.CrearCuentaAsync(DniAdministrador, "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        var pendiente = EscenarioDeInvitaciones.CookieDe(await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, administrador.Dni));

        var sinSesion = await _escenario.PedirAsync(HttpMethod.Post, $"/admin/personal/{objetivo.Id}/restablecer-segundo-factor", ApoyoDeAcceso.SubdominioA);
        var conSesionPendiente = await RestablecerAsync(pendiente, objetivo.Id, null);

        Assert.Equal(HttpStatusCode.Unauthorized, sinSesion.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, conSesionPendiente.StatusCode);
    }

    // ---------- escenario 9: el superadministrador ----------

    [Fact]
    public async Task El_superadministrador_restablece_el_segundo_factor_del_administrador_que_debe_configurarlo_de_nuevo()
    {
        var superadministrador = await _escenario.CrearCuentaAsync(DniSuper, "super@ejemplo.pe", conSegundoFactor: true, superadministrador: true);
        var cookie = await _escenario.SesionActivaAsync(superadministrador);
        var administrador = await _escenario.CrearCuentaAsync(
            DniAdministrador, "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        var sesionDelAdministrador = await _escenario.SesionActivaAsync(administrador);

        var restablecer = await RestablecerComoPlataformaAsync(cookie, _escenario.InstitucionA, new { referenciaSolicitud = Referencia });

        Assert.Equal(HttpStatusCode.NoContent, restablecer.StatusCode);
        Assert.Equal(string.Empty, await restablecer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM usuarios WHERE id = '{administrador.Id}' AND segundo_factor_activo = true"));
        Assert.Equal(HttpStatusCode.Unauthorized, await _escenario.EstadoDeLaSesionAsync(ApoyoDeAcceso.SubdominioA, sesionDelAdministrador));
        var inicio = await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, DniAdministrador);
        Assert.Equal("pendiente_configurar_segundo_factor", (await EscenarioDeInvitaciones.JsonAsync(inicio)).GetProperty("estado").GetString());
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM auditoria WHERE accion = 'segundo_factor.restablecido_por_superadministrador' AND motivo = '{Referencia}' AND institucion_id = '{_escenario.InstitucionA}'"));
    }

    // T156 (P074, FR-040 d): con varios administradores activos la plataforma no restablece a ninguno.
    [Fact]
    public async Task Con_varios_administradores_la_plataforma_responde_409_y_no_restablece_a_ninguno()
    {
        var superadministrador = await _escenario.CrearCuentaAsync(DniSuper, "super@ejemplo.pe", conSegundoFactor: true, superadministrador: true);
        var cookie = await _escenario.SesionActivaAsync(superadministrador);
        var primero = await _escenario.CrearCuentaAsync(
            DniAdministrador, "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        var segundo = await _escenario.CrearCuentaAsync(
            "60000002", "admin2@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);

        var respuesta = await RestablecerComoPlataformaAsync(cookie, _escenario.InstitucionA, new { referenciaSolicitud = Referencia });

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("varios_administradores", await respuesta.CodigoDelProblemaAsync());
        Assert.Contains("otro administrador de la institución", await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(2, await _escenario.ContarAsync(
            $"SELECT count(*) FROM usuarios WHERE id IN ('{primero.Id}', '{segundo.Id}') AND segundo_factor_activo = true"));
        Assert.Equal(0, await _escenario.ContarAsync(
            "SELECT count(*) FROM auditoria WHERE accion = 'segundo_factor.restablecido_por_superadministrador'"));
    }

    [Fact]
    public async Task Con_varios_administradores_se_rechaza_aunque_solo_uno_tenga_el_segundo_factor_activo()
    {
        var superadministrador = await _escenario.CrearCuentaAsync(DniSuper, "super@ejemplo.pe", conSegundoFactor: true, superadministrador: true);
        var cookie = await _escenario.SesionActivaAsync(superadministrador);
        var conSegundoFactor = await _escenario.CrearCuentaAsync(
            DniAdministrador, "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        await _escenario.CrearCuentaAsync(
            "60000002", "admin2@ejemplo.pe", conSegundoFactor: false, rolDePersonal: Roles.AdministradorDeInstitucion);

        var respuesta = await RestablecerComoPlataformaAsync(cookie, _escenario.InstitucionA, new { referenciaSolicitud = Referencia });

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM usuarios WHERE id = '{conSegundoFactor.Id}' AND segundo_factor_activo = true"));
    }

    [Fact]
    public async Task El_restablecimiento_de_la_plataforma_no_da_acceso_a_datos_de_la_institucion()
    {
        // La función SECURITY DEFINER es lo único que toca la cuenta del administrador: el contexto de plataforma no ve ninguna
        // fila de la institución y la respuesta no lleva datos.
        Assert.Equal(1, await _escenario.ContarAsync(
            "SELECT count(*) FROM pg_proc WHERE proname = 'restablecer_segundo_factor_de_administrador' AND prosecdef"));
        await _escenario.CrearCuentaAsync(DniAdministrador, "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);

        await using var conexion = await _escenario.AbrirComoAplicacionAsync("plataforma", null);
        await using var comando = new Npgsql.NpgsqlCommand("SELECT count(*) FROM usuarios WHERE institucion_id IS NOT NULL", conexion);
        Assert.Equal(0L, await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task La_plataforma_exige_la_referencia_y_rechaza_instituciones_inexistentes_o_sin_segundo_factor()
    {
        var superadministrador = await _escenario.CrearCuentaAsync(DniSuper, "super@ejemplo.pe", conSegundoFactor: true, superadministrador: true);
        var cookie = await _escenario.SesionActivaAsync(superadministrador);
        var administrador = await _escenario.CrearCuentaAsync(
            DniAdministrador, "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);

        var sinReferencia = await RestablecerComoPlataformaAsync(cookie, _escenario.InstitucionA, new { referenciaSolicitud = "  " });
        var inexistente = await RestablecerComoPlataformaAsync(cookie, Guid.NewGuid(), new { referenciaSolicitud = Referencia });
        var institucionSinAdministrador = await RestablecerComoPlataformaAsync(cookie, _escenario.InstitucionB, new { referenciaSolicitud = Referencia });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinReferencia.StatusCode);
        Assert.Equal("validacion", await sinReferencia.CodigoDelProblemaAsync());
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, institucionSinAdministrador.StatusCode);
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM usuarios WHERE id = '{administrador.Id}' AND segundo_factor_activo = true"));

        // Una vez restablecido, repetirlo no tiene sentido: el administrador ya no tiene segundo factor activo.
        Assert.Equal(HttpStatusCode.NoContent, (await RestablecerComoPlataformaAsync(cookie, _escenario.InstitucionA, new { referenciaSolicitud = Referencia })).StatusCode);
        var repetido = await RestablecerComoPlataformaAsync(cookie, _escenario.InstitucionA, new { referenciaSolicitud = Referencia });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, repetido.StatusCode);
        Assert.Equal("sin_segundo_factor", await repetido.CodigoDelProblemaAsync());
    }

    [Fact]
    public async Task Solo_el_superadministrador_desde_la_plataforma_puede_restablecer_el_segundo_factor_del_administrador()
    {
        var administrador = await _escenario.CrearCuentaAsync(
            DniAdministrador, "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        var cookieDelAdministrador = await _escenario.SesionActivaAsync(administrador);

        var desdeLaInstitucion = await _escenario.PedirAsync(
            HttpMethod.Post, $"/plataforma/instituciones/{_escenario.InstitucionA}/administrador/restablecer-segundo-factor",
            ApoyoDeAcceso.SubdominioA, new { referenciaSolicitud = Referencia }, cookieDelAdministrador);
        var sinSesion = await _escenario.PedirAsync(
            HttpMethod.Post, $"/plataforma/instituciones/{_escenario.InstitucionA}/administrador/restablecer-segundo-factor",
            ApoyoDeAcceso.Plataforma, new { referenciaSolicitud = Referencia });

        Assert.Equal(HttpStatusCode.Forbidden, desdeLaInstitucion.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, sinSesion.StatusCode);
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM usuarios WHERE id = '{administrador.Id}' AND segundo_factor_activo = true"));
    }

    // ---------- apoyo ----------

    private async Task<string> SesionDeAdministradorAsync()
    {
        var administrador = await _escenario.CrearCuentaAsync(
            DniAdministrador, "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        return await _escenario.SesionActivaAsync(administrador);
    }

    private Task<HttpResponseMessage> RestablecerAsync(string cookie, Guid usuarioId, object? cuerpo)
        => _escenario.PedirAsync(
            HttpMethod.Post, $"/admin/personal/{usuarioId}/restablecer-segundo-factor", ApoyoDeAcceso.SubdominioA, cuerpo, cookie);

    private Task<HttpResponseMessage> RestablecerComoPlataformaAsync(string cookie, Guid institucionId, object cuerpo)
        => _escenario.PedirAsync(
            HttpMethod.Post, $"/plataforma/instituciones/{institucionId}/administrador/restablecer-segundo-factor", ApoyoDeAcceso.Plataforma, cuerpo, cookie);
}
