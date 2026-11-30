using System.Net;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Api.IntegrationTests.Autenticacion;

/// <summary>
/// T110 (FR-021, FR-022, FR-023, FR-043) con la API real y PostgreSQL real: escenarios 4, 5, 7 y 14 de la historia 4. Activar y
/// desactivar el segundo factor, su obligatoriedad para el personal y el superadministrador, el uso de un código de recuperación y
/// el acceso del superadministrador solo desde <c>admin</c> con segundo factor. Fallan hasta que T113 implemente lo que falta.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class SegundoFactorTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Contrasena = EscenarioDeInvitaciones.Contrasena;
    private const string Dni = "45678912";
    private const string Correo = "rosa.quispe@ejemplo.pe";

    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync()
        => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    // ---------- escenario 4: activar y desactivar (administrado) ----------

    [Fact]
    public async Task Un_administrado_activa_el_segundo_factor_recibe_10_codigos_y_el_siguiente_inicio_de_sesion_lo_exige()
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo);
        var cookie = await _escenario.SesionActivaAsync(cuenta);

        var codigos = await ActivarSegundoFactorAsync(cookie);

        Assert.Equal(10, codigos.Count);
        var siguiente = await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni);
        Assert.Equal("pendiente_segundo_factor", (await EscenarioDeInvitaciones.JsonAsync(siguiente)).GetProperty("estado").GetString());
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("segundo_factor.activado"));
    }

    [Fact]
    public async Task El_administrado_desactiva_el_segundo_factor_con_su_contrasena_y_un_codigo_y_vuelve_a_entrar_directo()
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true);
        var cookie = await _escenario.SesionActivaAsync(cuenta);
        _escenario.Reloj.Avanzar(TimeSpan.FromSeconds(31));

        var desactivar = await DesactivarAsync(cookie, Contrasena, _escenario.CodigoActual(cuenta));

        Assert.Equal(HttpStatusCode.NoContent, desactivar.StatusCode);
        var inicio = await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni);
        Assert.Equal("activa", (await EscenarioDeInvitaciones.JsonAsync(inicio)).GetProperty("estado").GetString());
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("segundo_factor.desactivado"));
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM tokens_usuario WHERE valor <> ''"));
    }

    // T157 (P074, FR-021): al desactivarlo se avisa por correo, sin datos personales ni códigos.
    [Fact]
    public async Task Al_desactivar_el_segundo_factor_se_avisa_por_correo_sin_datos_personales()
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true);
        var cookie = await _escenario.SesionActivaAsync(cuenta);
        _escenario.Reloj.Avanzar(TimeSpan.FromSeconds(31));

        var desactivar = await DesactivarAsync(cookie, Contrasena, _escenario.CodigoActual(cuenta));

        Assert.Equal(HttpStatusCode.NoContent, desactivar.StatusCode);
        var avisos = (await _escenario.CorreosAAsync(Correo)).Where(t => t.Contains("verificación en dos pasos", StringComparison.OrdinalIgnoreCase)).ToList();
        var aviso = Assert.Single(avisos);
        Assert.Contains("Si no fue usted", aviso, StringComparison.Ordinal);
        Assert.DoesNotContain(Dni, aviso, StringComparison.Ordinal);
        Assert.DoesNotContain(Contrasena, aviso, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Si_se_rechaza_la_desactivacion_no_se_envia_ningun_aviso()
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true);
        var cookie = await _escenario.SesionActivaAsync(cuenta);

        await DesactivarAsync(cookie, "no-es-la-contrasena-actual", "000000");

        Assert.DoesNotContain(
            await _escenario.CorreosAAsync(Correo), t => t.Contains("verificación en dos pasos", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Desactivar_con_la_contrasena_o_el_codigo_incorrectos_se_rechaza_y_el_segundo_factor_sigue_activo()
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true);
        var cookie = await _escenario.SesionActivaAsync(cuenta);
        _escenario.Reloj.Avanzar(TimeSpan.FromSeconds(31));
        var correcto = _escenario.CodigoActual(cuenta);
        var incorrecto = correcto == "000000" ? "000001" : "000000";

        var contrasenaMal = await DesactivarAsync(cookie, "no-es-la-contrasena-actual", correcto);
        var codigoMal = await DesactivarAsync(cookie, Contrasena, incorrecto);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, contrasenaMal.StatusCode);
        Assert.Equal("credenciales_invalidas", await contrasenaMal.CodigoDelProblemaAsync());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, codigoMal.StatusCode);
        Assert.Equal("codigo_invalido", await codigoMal.CodigoDelProblemaAsync());
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM usuarios WHERE id = '{cuenta.Id}' AND segundo_factor_activo = true"));
        Assert.Equal(0, await _escenario.EventosDeAuditoriaAsync("segundo_factor.desactivado"));
    }

    [Fact]
    public async Task Sin_sesion_activa_no_se_puede_desactivar_el_segundo_factor()
    {
        var sinSesion = await _escenario.PedirAsync(HttpMethod.Delete, "/cuenta/segundo-factor", ApoyoDeAcceso.SubdominioA,
            new { contrasenaActual = Contrasena, codigo = "123456" });

        Assert.Equal(HttpStatusCode.Unauthorized, sinSesion.StatusCode);
    }

    // ---------- escenario 5 y FR-022/FR-043: obligatoriedad ----------

    [Theory]
    [InlineData(Roles.MesaDePartes)]
    [InlineData(Roles.ResponsableDeArea)]
    [InlineData(Roles.Director)]
    [InlineData(Roles.AdministradorDeInstitucion)]
    public async Task El_personal_no_puede_desactivar_el_segundo_factor(string rol)
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true, rolDePersonal: rol);
        var cookie = await _escenario.SesionActivaAsync(cuenta);
        _escenario.Reloj.Avanzar(TimeSpan.FromSeconds(31));

        var desactivar = await DesactivarAsync(cookie, Contrasena, _escenario.CodigoActual(cuenta));

        Assert.Equal(HttpStatusCode.Forbidden, desactivar.StatusCode);
        Assert.Equal("segundo_factor_obligatorio", await desactivar.CodigoDelProblemaAsync());
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM usuarios WHERE id = '{cuenta.Id}' AND segundo_factor_activo = true"));
    }

    [Fact]
    public async Task El_superadministrador_no_puede_desactivar_el_segundo_factor()
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true, superadministrador: true);
        var cookie = await _escenario.SesionActivaAsync(cuenta);
        _escenario.Reloj.Avanzar(TimeSpan.FromSeconds(31));

        var desactivar = await _escenario.PedirAsync(HttpMethod.Delete, "/cuenta/segundo-factor", ApoyoDeAcceso.Plataforma,
            new { contrasenaActual = Contrasena, codigo = _escenario.CodigoActual(cuenta) }, cookie);

        Assert.Equal(HttpStatusCode.Forbidden, desactivar.StatusCode);
        Assert.Equal("segundo_factor_obligatorio", await desactivar.CodigoDelProblemaAsync());
    }

    [Fact]
    public async Task El_personal_sin_segundo_factor_debe_configurarlo_antes_de_acceder_a_cualquier_funcion()
    {
        await _escenario.CrearCuentaAsync(Dni, Correo, rolDePersonal: Roles.MesaDePartes);

        var inicio = await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni);
        var cookie = EscenarioDeInvitaciones.CookieDe(inicio);

        Assert.Equal("pendiente_configurar_segundo_factor", (await EscenarioDeInvitaciones.JsonAsync(inicio)).GetProperty("estado").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await _escenario.PedirAsync(HttpMethod.Get, "/cuenta", ApoyoDeAcceso.SubdominioA, null, cookie)).StatusCode);
        var codigos = await ActivarSegundoFactorAsync(cookie);
        Assert.Equal(10, codigos.Count);
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(HttpMethod.Get, "/cuenta", ApoyoDeAcceso.SubdominioA, null, cookie)).StatusCode);
    }

    [Fact]
    public async Task Con_el_segundo_factor_activo_el_personal_inicia_sesion_con_su_codigo_y_queda_activo()
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true, rolDePersonal: Roles.Director);

        var cookie = await _escenario.SesionActivaAsync(cuenta);

        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, "/auth/sesion", ApoyoDeAcceso.SubdominioA, null, cookie);
        var sesion = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("activa", sesion.GetProperty("estado").GetString());
        Assert.Equal(Roles.Director, sesion.GetProperty("roles")[0].GetString());
    }

    // ---------- escenario 7: código de recuperación ----------

    [Fact]
    public async Task Con_un_codigo_de_recuperacion_se_accede_el_codigo_se_invalida_y_se_pide_configurar_de_nuevo()
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);
        var inicio = await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni);
        var cookie = EscenarioDeInvitaciones.CookieDe(inicio);
        var usado = cuenta.Codigos[0];

        var recuperacion = await _escenario.PedirAsync(
            HttpMethod.Post, "/auth/segundo-factor/recuperacion", ApoyoDeAcceso.SubdominioA, new { codigoRecuperacion = usado }, cookie);

        Assert.Equal(HttpStatusCode.OK, recuperacion.StatusCode);
        Assert.Equal("pendiente_configurar_segundo_factor", (await EscenarioDeInvitaciones.JsonAsync(recuperacion)).GetProperty("estado").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await _escenario.PedirAsync(HttpMethod.Get, "/cuenta", ApoyoDeAcceso.SubdominioA, null, cookie)).StatusCode);

        // Configura de nuevo: los códigos anteriores (también los que no se usaron) dejan de valer.
        var nuevos = await ActivarSegundoFactorAsync(cookie);
        Assert.Equal(10, nuevos.Count);
        var otraSesion = EscenarioDeInvitaciones.CookieDe(await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni));
        foreach (var viejo in new[] { usado, cuenta.Codigos[1] })
        {
            var intento = await _escenario.PedirAsync(
                HttpMethod.Post, "/auth/segundo-factor/recuperacion", ApoyoDeAcceso.SubdominioA, new { codigoRecuperacion = viejo }, otraSesion);
            Assert.Equal(HttpStatusCode.Unauthorized, intento.StatusCode);
            Assert.Equal("codigo_invalido", await intento.CodigoDelProblemaAsync());
        }

        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("segundo_factor.codigo_recuperacion_usado"));
    }

    [Fact]
    public async Task Un_codigo_de_recuperacion_nuevo_tambien_sirve_una_sola_vez()
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true);
        var primera = EscenarioDeInvitaciones.CookieDe(await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni));
        var segunda = EscenarioDeInvitaciones.CookieDe(await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni));

        var uno = await _escenario.PedirAsync(HttpMethod.Post, "/auth/segundo-factor/recuperacion", ApoyoDeAcceso.SubdominioA,
            new { codigoRecuperacion = cuenta.Codigos[2] }, primera);
        var dos = await _escenario.PedirAsync(HttpMethod.Post, "/auth/segundo-factor/recuperacion", ApoyoDeAcceso.SubdominioA,
            new { codigoRecuperacion = cuenta.Codigos[2] }, segunda);

        Assert.Equal(HttpStatusCode.OK, uno.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, dos.StatusCode);
    }

    // ---------- escenario 14: superadministrador ----------

    [Fact]
    public async Task El_superadministrador_no_inicia_sesion_desde_una_institucion()
    {
        await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true, superadministrador: true);

        var desdeUnaInstitucion = await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, Dni);

        Assert.Equal(HttpStatusCode.Unauthorized, desdeUnaInstitucion.StatusCode);
        Assert.Equal("credenciales_invalidas", await desdeUnaInstitucion.CodigoDelProblemaAsync());
    }

    [Fact]
    public async Task Desde_el_acceso_de_administracion_el_superadministrador_debe_superar_el_segundo_factor_antes_de_cualquier_funcion()
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true, superadministrador: true);
        var inicio = await _escenario.IniciarSesionAsync(ApoyoDeAcceso.Plataforma, Dni);
        var cookie = EscenarioDeInvitaciones.CookieDe(inicio);

        Assert.Equal("pendiente_segundo_factor", (await EscenarioDeInvitaciones.JsonAsync(inicio)).GetProperty("estado").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await _escenario.PedirAsync(HttpMethod.Get, "/plataforma/instituciones", ApoyoDeAcceso.Plataforma, null, cookie)).StatusCode);

        _escenario.Reloj.Avanzar(TimeSpan.FromSeconds(31));
        var verificacion = await _escenario.PedirAsync(
            HttpMethod.Post, "/auth/segundo-factor", ApoyoDeAcceso.Plataforma, new { codigo = _escenario.CodigoActual(cuenta) }, cookie);
        Assert.Equal(HttpStatusCode.OK, verificacion.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(HttpMethod.Get, "/plataforma/instituciones", ApoyoDeAcceso.Plataforma, null, cookie)).StatusCode);
    }

    [Fact]
    public async Task El_superadministrador_sin_segundo_factor_solo_puede_configurarlo_y_una_sesion_de_institucion_no_sirve_en_la_plataforma()
    {
        await _escenario.CrearCuentaAsync(Dni, Correo, superadministrador: true);
        var inicio = await _escenario.IniciarSesionAsync(ApoyoDeAcceso.Plataforma, Dni);
        var cookie = EscenarioDeInvitaciones.CookieDe(inicio);

        Assert.Equal("pendiente_configurar_segundo_factor", (await EscenarioDeInvitaciones.JsonAsync(inicio)).GetProperty("estado").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await _escenario.PedirAsync(HttpMethod.Get, "/plataforma/instituciones", ApoyoDeAcceso.Plataforma, null, cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _escenario.PedirAsync(HttpMethod.Get, "/auth/sesion", ApoyoDeAcceso.SubdominioA, null, cookie)).StatusCode);
    }

    // ---------- apoyo ----------

    /// <summary>Configura y confirma el segundo factor de la sesión indicada; devuelve los 10 códigos de recuperación.</summary>
    private async Task<IReadOnlyList<string>> ActivarSegundoFactorAsync(string cookie)
    {
        var subdominio = ApoyoDeAcceso.SubdominioA;
        var inicio = await _escenario.PedirAsync(HttpMethod.Post, "/cuenta/segundo-factor", subdominio, null, cookie);
        Assert.Equal(HttpStatusCode.OK, inicio.StatusCode);
        var clave = (await EscenarioDeInvitaciones.JsonAsync(inicio)).GetProperty("claveManual").GetString()!;
        _escenario.Reloj.Avanzar(TimeSpan.FromSeconds(31));
        var codigo = Totp.Calcular(Base32.Decodificar(clave), Totp.PasoDe(_escenario.Reloj.AhoraUtc));
        var confirmacion = await _escenario.PedirAsync(HttpMethod.Post, "/cuenta/segundo-factor/confirmar", subdominio, new { codigo }, cookie);
        Assert.Equal(HttpStatusCode.OK, confirmacion.StatusCode);
        return [.. (await EscenarioDeInvitaciones.JsonAsync(confirmacion)).GetProperty("codigosRecuperacion").EnumerateArray().Select(c => c.GetString()!)];
    }

    private Task<HttpResponseMessage> DesactivarAsync(string cookie, string contrasenaActual, string codigo)
        => _escenario.PedirAsync(HttpMethod.Delete, "/cuenta/segundo-factor", ApoyoDeAcceso.SubdominioA, new { contrasenaActual, codigo }, cookie);
}
