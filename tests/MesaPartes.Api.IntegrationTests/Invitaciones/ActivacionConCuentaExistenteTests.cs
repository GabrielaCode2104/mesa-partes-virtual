using System.Net;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Api.IntegrationTests.Invitaciones;

/// <summary>
/// T119 (FR-028, FR-048), escenarios 10 y 11 de la historia 5 con la API real y PostgreSQL real: una invitación de personal dirigida
/// a una persona que ya tiene cuenta en la institución solo se activa con la sesión de esa misma cuenta y con el correo de la
/// invitación igual al correo verificado de la cuenta; el token por sí solo no basta, y activación y rechazos quedan en la auditoría.
/// Fallan hasta que T123 y T125 los implementen.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class ActivacionConCuentaExistenteTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string DniDeLaCuenta = "70000012";
    private const string CorreoDeLaCuenta = "rosa@ejemplo.pe";
    private const string DniDeOtra = "70000034";

    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync()
        => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    // ---------- escenario 10: activación correcta ----------

    [Fact]
    public async Task Con_la_sesion_de_la_misma_cuenta_se_agrega_el_perfil_de_personal_sin_duplicar_la_cuenta()
    {
        var cuenta = await _escenario.CrearCuentaAsync(DniDeLaCuenta, CorreoDeLaCuenta, conSegundoFactor: true);
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.MesaDePartes, "Rosa Quispe", CorreoDeLaCuenta);
        var cookie = await _escenario.SesionActivaAsync(cuenta);

        var respuesta = await ActivarAsync(token, cookie);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var sesion = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("activa", sesion.GetProperty("estado").GetString()); // ya tiene segundo factor: no debe configurarlo de nuevo
        Assert.Equal([Roles.MesaDePartes], sesion.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM perfiles_personal WHERE usuario_id = '{cuenta.Id}' AND rol = 'mesa_partes' AND estado = 'activo'"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM usuarios WHERE institucion_id = '" + _escenario.InstitucionA + "' AND id <> '" + _escenario.CreadorDeInvitaciones + "'"));
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("personal.invitacion_activada"));
    }

    [Fact]
    public async Task Sin_segundo_factor_la_sesion_queda_pendiente_de_configurarlo()
    {
        var cuenta = await _escenario.CrearCuentaAsync(DniDeLaCuenta, CorreoDeLaCuenta); // administrado sin segundo factor
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.Director, "Rosa Quispe", CorreoDeLaCuenta);
        var cookie = await _escenario.SesionActivaAsync(cuenta);

        var respuesta = await ActivarAsync(token, cookie);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.Equal("pendiente_configurar_segundo_factor", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("estado").GetString());
    }

    [Fact]
    public async Task La_invitacion_se_usa_una_sola_vez_y_el_rol_llega_a_los_inicios_de_sesion_siguientes()
    {
        var cuenta = await _escenario.CrearCuentaAsync(DniDeLaCuenta, CorreoDeLaCuenta, conSegundoFactor: true);
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.Director, "Rosa Quispe", CorreoDeLaCuenta);
        var cookie = await _escenario.SesionActivaAsync(cuenta);
        await ActivarAsync(token, cookie);

        var repetida = await ActivarAsync(token, cookie);
        var nuevaSesion = await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, DniDeLaCuenta);

        Assert.Equal(HttpStatusCode.NotFound, repetida.StatusCode);
        Assert.Equal("invitacion_invalida", await repetida.CodigoDelProblemaAsync());
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM perfiles_personal WHERE usuario_id = '{cuenta.Id}'"));
        Assert.Equal([Roles.Director], (await EscenarioDeInvitaciones.JsonAsync(nuevaSesion)).GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
    }

    // ---------- escenario 11: rechazos ----------

    [Fact]
    public async Task Sin_sesion_el_token_por_si_solo_no_basta_y_el_intento_queda_en_la_auditoria()
    {
        var cuenta = await _escenario.CrearCuentaAsync(DniDeLaCuenta, CorreoDeLaCuenta, conSegundoFactor: true);
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.MesaDePartes, "Rosa Quispe", CorreoDeLaCuenta);

        var respuesta = await ActivarAsync(token, cookie: null);

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
        Assert.Equal("no_autenticado", await respuesta.CodigoDelProblemaAsync());
        await AssertNoSeAgregoPerfilAsync(cuenta.Id, rechazos: 1);
        Assert.Equal(HttpStatusCode.OK, (await Consultar(token)).StatusCode); // la invitación sigue vigente
    }

    [Fact]
    public async Task Con_una_sesion_pendiente_del_segundo_factor_se_trata_como_sin_sesion()
    {
        var cuenta = await _escenario.CrearCuentaAsync(DniDeLaCuenta, CorreoDeLaCuenta, conSegundoFactor: true);
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.MesaDePartes, "Rosa Quispe", CorreoDeLaCuenta);
        var soloContrasena = EscenarioDeInvitaciones.CookieDe(await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, DniDeLaCuenta));

        var respuesta = await ActivarAsync(token, soloContrasena);

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
        await AssertNoSeAgregoPerfilAsync(cuenta.Id, rechazos: 1);
    }

    [Fact]
    public async Task Con_la_sesion_de_otra_cuenta_se_rechaza_con_403_y_no_se_agrega_ningun_perfil()
    {
        var cuenta = await _escenario.CrearCuentaAsync(DniDeLaCuenta, CorreoDeLaCuenta, conSegundoFactor: true);
        var otra = await _escenario.CrearCuentaAsync(DniDeOtra, "otra@ejemplo.pe", conSegundoFactor: true);
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.MesaDePartes, "Rosa Quispe", CorreoDeLaCuenta);
        var cookieDeOtra = await _escenario.SesionActivaAsync(otra);

        var respuesta = await ActivarAsync(token, cookieDeOtra);

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Equal("invitacion_no_corresponde", await respuesta.CodigoDelProblemaAsync());
        await AssertNoSeAgregoPerfilAsync(cuenta.Id, rechazos: 1);
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM perfiles_personal WHERE usuario_id = '{otra.Id}'"));
    }

    [Fact]
    public async Task Si_el_correo_de_la_invitacion_no_coincide_con_el_correo_verificado_de_la_cuenta_se_rechaza()
    {
        var cuenta = await _escenario.CrearCuentaAsync(DniDeLaCuenta, CorreoDeLaCuenta, conSegundoFactor: true);
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.MesaDePartes, "Rosa Quispe", CorreoDeLaCuenta);
        var cookie = await _escenario.SesionActivaAsync(cuenta);
        // El correo de la cuenta cambia después de enviada la invitación: ya no coincide.
        await _escenario.EjecutarComoPropietarioAsync($"UPDATE usuarios SET correo_idx = 'correo-distinto' WHERE id = '{cuenta.Id}'");

        var respuesta = await ActivarAsync(token, cookie);

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Equal("invitacion_no_corresponde", await respuesta.CodigoDelProblemaAsync());
        await AssertNoSeAgregoPerfilAsync(cuenta.Id, rechazos: 1);
    }

    [Fact]
    public async Task Si_el_correo_de_la_cuenta_no_esta_verificado_se_rechaza()
    {
        var cuenta = await _escenario.CrearCuentaAsync(DniDeLaCuenta, CorreoDeLaCuenta, conSegundoFactor: true);
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.MesaDePartes, "Rosa Quispe", CorreoDeLaCuenta);
        var cookie = await _escenario.SesionActivaAsync(cuenta);
        await _escenario.EjecutarComoPropietarioAsync($"UPDATE usuarios SET correo_verificado = false WHERE id = '{cuenta.Id}'");

        var respuesta = await ActivarAsync(token, cookie);

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        await AssertNoSeAgregoPerfilAsync(cuenta.Id, rechazos: 1);
    }

    [Fact]
    public async Task La_sesion_de_una_cuenta_de_otra_institucion_no_activa_la_invitacion()
    {
        await _escenario.CrearCuentaAsync(DniDeLaCuenta, CorreoDeLaCuenta);
        var token = await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.MesaDePartes, "Rosa Quispe", CorreoDeLaCuenta);
        var deB = await _escenario.CrearCuentaAsync(DniDeLaCuenta, CorreoDeLaCuenta, institucion: _escenario.InstitucionB);
        var cookieDeB = await _escenario.SesionActivaAsync(deB);

        var desdeB = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", ApoyoDeAcceso.SubdominioB, new { token }, cookieDeB);
        var cruzada = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", ApoyoDeAcceso.SubdominioA, new { token }, cookieDeB);

        Assert.Equal(HttpStatusCode.NotFound, desdeB.StatusCode); // la invitación no existe en B
        Assert.Equal(HttpStatusCode.Unauthorized, cruzada.StatusCode); // la cookie de B no vale en A
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM perfiles_personal"));
    }

    // ---------- apoyo ----------

    private async Task AssertNoSeAgregoPerfilAsync(Guid usuarioId, int rechazos)
    {
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM perfiles_personal WHERE usuario_id = '{usuarioId}'"));
        Assert.Equal(rechazos, await _escenario.EventosDeAuditoriaAsync("personal.invitacion_rechazada"));
        Assert.Equal(0, await _escenario.EventosDeAuditoriaAsync("personal.invitacion_activada"));
    }

    private Task<HttpResponseMessage> ActivarAsync(string token, string? cookie)
        => _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", ApoyoDeAcceso.SubdominioA, new { token }, cookie);

    private Task<HttpResponseMessage> Consultar(string token)
        => _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/consultar", ApoyoDeAcceso.SubdominioA, new { token });
}
