using System.Net;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using static MesaPartes.Api.IntegrationTests.Registro.ApoyoDeRegistro;

namespace MesaPartes.Api.IntegrationTests.Registro;

/// <summary>
/// T092 (FR-010, FR-011, FR-014, FR-016, FR-017, FR-038, SC-004; escenarios 4, 5, 7 y 8) con la API real y PostgreSQL real: DNI
/// repetido en la institución, el mismo DNI en otra institución con su propia casilla, correo repetido con otro DNI, envío doble
/// simultáneo con una sola cuenta y una sola casilla, y casilla con la bandeja vacía. Fallan hasta que T097 cree los controladores.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class UnicidadYCasillaTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync() => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    private async Task<string> RegistrarYObtenerCookieAsync(Datos datos, string subdominio = Subdominio)
    {
        var registro = await RegistroIdAsync(await _escenario.IniciarAsync(datos, subdominio));
        var (correo, celular) = await _escenario.CodigosAsync();
        var respuesta = await _escenario.VerificarAsync(registro, correo, celular, subdominio);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return EscenarioDeInvitaciones.CookieDe(respuesta);
    }

    // ---------- escenario 4: DNI repetido en la institución ----------

    [Fact]
    public async Task Un_DNI_ya_registrado_en_la_institucion_se_rechaza_sin_segunda_cuenta_ni_segunda_casilla_y_sin_exponer_al_titular()
    {
        await RegistrarYObtenerCookieAsync(new Datos());

        var respuesta = await _escenario.IniciarAsync(new Datos(Correo: "otra.persona@gmail.com", Celular: "912345678"));

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        var texto = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("dni_ya_registrado", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("maria.quispe", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("María", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("987654321", texto, StringComparison.Ordinal);
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM casillas"));
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM registros_pendientes"));
    }

    // ---------- escenario 5: el mismo DNI en otra institución ----------

    [Fact]
    public async Task El_mismo_DNI_en_otra_institucion_crea_una_cuenta_y_una_casilla_independientes()
    {
        await RegistrarYObtenerCookieAsync(new Datos());

        var cookieB = await RegistrarYObtenerCookieAsync(new Datos(), OtroSubdominio);

        Assert.Equal(2, await _escenario.ContarAsync("SELECT count(*) FROM casillas"));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM casillas WHERE institucion_id = '{_escenario.InstitucionA}'"));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM casillas WHERE institucion_id = '{_escenario.InstitucionB}'"));
        Assert.Equal(6, await _escenario.ContarAsync("SELECT count(*) FROM aceptaciones"));
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(HttpMethod.Get, "/casilla", OtroSubdominio, null, cookieB)).StatusCode);
    }

    [Fact]
    public async Task La_sesion_de_una_institucion_no_sirve_para_abrir_la_casilla_en_la_otra()
    {
        var cookieA = await RegistrarYObtenerCookieAsync(new Datos());

        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, "/casilla", OtroSubdominio, null, cookieA);

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    // ---------- escenario 7: correo repetido con otro DNI ----------

    [Fact]
    public async Task Un_correo_ya_asociado_en_la_institucion_se_rechaza_con_otro_DNI_sin_revelar_al_titular()
    {
        await RegistrarYObtenerCookieAsync(new Datos());

        var respuesta = await _escenario.IniciarAsync(new Datos(Dni: "70123456", Celular: "912345678"));

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        var texto = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("correo_no_disponible", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("45879123", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("María", texto, StringComparison.Ordinal);
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM casillas"));
    }

    [Fact]
    public async Task El_mismo_correo_en_otra_institucion_si_se_puede_usar()
    {
        await RegistrarYObtenerCookieAsync(new Datos());

        var respuesta = await _escenario.IniciarAsync(new Datos(Dni: "70123456", Celular: "912345678"), OtroSubdominio);

        Assert.Equal(HttpStatusCode.Accepted, respuesta.StatusCode);
    }

    // ---------- envío doble simultáneo (SC-004) ----------

    [Fact]
    public async Task Dos_verificaciones_simultaneas_del_mismo_registro_terminan_en_una_sola_cuenta_y_una_sola_casilla()
    {
        var registro = await RegistroIdAsync(await _escenario.IniciarAsync());
        var (correo, celular) = await _escenario.CodigosAsync();

        var respuestas = await Task.WhenAll(
            _escenario.VerificarAsync(registro, correo, celular),
            _escenario.VerificarAsync(registro, correo, celular));

        Assert.Equal(1, respuestas.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM casillas"));
        Assert.Equal(3, await _escenario.ContarAsync("SELECT count(*) FROM aceptaciones"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM usuarios WHERE id NOT IN (SELECT creada_por FROM invitaciones) AND NOT es_superadministrador AND institucion_id IS NOT NULL"));
    }

    [Fact]
    public async Task Dos_registros_simultaneos_con_el_mismo_DNI_terminan_en_una_sola_cuenta()
    {
        var primero = await RegistroIdAsync(await _escenario.IniciarAsync(new Datos()));
        var (correo1, celular1) = await _escenario.CodigosAsync();
        var segundo = await RegistroIdAsync(await _escenario.IniciarAsync(new Datos(Correo: "otra.persona@gmail.com", Celular: "912345678")));
        var (correo2, celular2) = await _escenario.CodigosAsync();

        var respuestas = await Task.WhenAll(
            _escenario.VerificarAsync(primero, correo1, celular1),
            _escenario.VerificarAsync(segundo, correo2, celular2));

        Assert.Equal(1, respuestas.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM casillas"));
    }

    // ---------- escenario 8: la casilla vacía ----------

    [Fact]
    public async Task La_casilla_recien_creada_tiene_la_bandeja_vacia_con_contadores_en_cero()
    {
        var cookie = await RegistrarYObtenerCookieAsync(new Datos());

        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, "/casilla", Subdominio, null, cookie);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var casilla = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("activa", casilla.GetProperty("estado").GetString());
        Assert.True(DateTimeOffset.TryParse(casilla.GetProperty("activadaEn").GetString(), out _));
        var contadores = casilla.GetProperty("contadores");
        Assert.Equal(0, contadores.GetProperty("notificaciones").GetInt32());
        Assert.Equal(0, contadores.GetProperty("solicitudes").GetInt32());
        Assert.Equal(0, contadores.GetProperty("documentos").GetInt32());
        Assert.Empty(casilla.GetProperty("elementos").EnumerateArray());
    }

    [Fact]
    public async Task Sin_sesion_no_se_puede_abrir_la_casilla()
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, "/casilla", Subdominio);

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task Solo_el_titular_accede_a_su_casilla_la_de_otra_persona_no_se_ve()
    {
        var cookieDeMaria = await RegistrarYObtenerCookieAsync(new Datos());
        var cookieDeJose = await RegistrarYObtenerCookieAsync(new Datos(Dni: "70123456", Correo: "jose.huaman@gmail.com", Celular: "912345678", Nombres: "José Huamán Ríos"));

        // /casilla no recibe identificadores: cada sesión ve únicamente la suya.
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(HttpMethod.Get, "/casilla", Subdominio, null, cookieDeMaria)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(HttpMethod.Get, "/casilla", Subdominio, null, cookieDeJose)).StatusCode);
        Assert.Equal(2, await _escenario.ContarAsync("SELECT count(*) FROM casillas"));
        Assert.Equal(2, await _escenario.ContarAsync("SELECT count(DISTINCT usuario_id) FROM casillas"));
    }

    [Fact]
    public async Task Una_cuenta_sin_perfil_de_administrado_recibe_403_sin_casilla()
    {
        var (_, cookie) = await IniciarSesionDeSuperadministradorEnLaInstitucionAsync();

        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, "/casilla", Subdominio, null, cookie);

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Equal("sin_casilla", await CodigoDelProblemaAsync(respuesta));
    }

    /// <summary>Sesión activa de la cuenta de la institución que crea las invitaciones: es personal y no tiene casilla.</summary>
    private async Task<(Guid UsuarioId, string Cookie)> IniciarSesionDeSuperadministradorEnLaInstitucionAsync()
    {
        var cookie = await Instituciones.ApoyoDeInstituciones.IniciarSesionDeInstitucionAsync(_escenario, _escenario.InstitucionA, MesaPartes.Domain.Seguridad.Roles.MesaDePartes);
        return (_escenario.CreadorDeInvitaciones, cookie);
    }
}
