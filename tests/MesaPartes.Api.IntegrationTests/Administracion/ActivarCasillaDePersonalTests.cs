using System.Net;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Registro;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Api.IntegrationTests.Administracion;

/// <summary>
/// T125 (FR-010, clarificación 1): un miembro del personal activa su perfil de administrado (casilla) con <c>POST /cuenta/casilla/activar</c>
/// aceptando los tres textos legales vigentes. Estas pruebas no estaban en T119, que no cubre este endpoint; se escribieron en rojo antes
/// de implementarlo.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class ActivarCasillaDePersonalTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Dni = "60000002";

    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync()
        => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task El_personal_activa_su_casilla_aceptando_los_tres_textos_y_queda_en_la_auditoria()
    {
        var (cuenta, cookie) = await PersonalConSesionAsync();

        var respuesta = await ActivarAsync(cookie, await AceptacionesVigentesAsync());

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var casilla = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("activa", casilla.GetProperty("estado").GetString());
        Assert.Equal(0, casilla.GetProperty("elementos").GetArrayLength());
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM casillas WHERE usuario_id = '{cuenta.Id}'"));
        Assert.Equal(3, await _escenario.ContarAsync($"SELECT count(*) FROM aceptaciones WHERE usuario_id = '{cuenta.Id}'"));
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("usuario.casilla_activada"));
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("usuario.aceptaciones_registradas"));
    }

    [Fact]
    public async Task Con_la_casilla_activada_la_cuenta_ya_puede_abrirla()
    {
        var (_, cookie) = await PersonalConSesionAsync();
        await ActivarAsync(cookie, await AceptacionesVigentesAsync());

        var casilla = await _escenario.PedirAsync(HttpMethod.Get, "/casilla", ApoyoDeAcceso.SubdominioA, null, cookie);

        Assert.Equal(HttpStatusCode.OK, casilla.StatusCode);
    }

    [Fact]
    public async Task Sin_aceptar_los_tres_textos_vigentes_se_rechaza_y_no_se_crea_la_casilla()
    {
        var (cuenta, cookie) = await PersonalConSesionAsync();
        var (terminos, datos, _) = await _escenario.TextosAsync();

        var respuesta = await ActivarAsync(cookie, new { terminosNotificacionId = terminos, datosPersonalesId = datos, declaracionJuradaId = Guid.CreateVersion7() });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("aceptacion_requerida", await respuesta.CodigoDelProblemaAsync());
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM casillas WHERE usuario_id = '{cuenta.Id}'"));
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM aceptaciones WHERE usuario_id = '{cuenta.Id}'"));
    }

    [Fact]
    public async Task Quien_ya_tiene_casilla_recibe_409_casilla_existente_sin_duplicarla()
    {
        var (cuenta, cookie) = await PersonalConSesionAsync();
        var aceptaciones = await AceptacionesVigentesAsync();
        await ActivarAsync(cookie, aceptaciones);

        var repetida = await ActivarAsync(cookie, aceptaciones);

        Assert.Equal(HttpStatusCode.Conflict, repetida.StatusCode);
        Assert.Equal("casilla_existente", await repetida.CodigoDelProblemaAsync());
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM casillas WHERE usuario_id = '{cuenta.Id}'"));
        Assert.Equal(3, await _escenario.ContarAsync($"SELECT count(*) FROM aceptaciones WHERE usuario_id = '{cuenta.Id}'"));
    }

    [Fact]
    public async Task Sin_sesion_responde_401()
    {
        var respuesta = await _escenario.PedirAsync(
            HttpMethod.Post, "/cuenta/casilla/activar", ApoyoDeAcceso.SubdominioA, new { aceptaciones = await AceptacionesVigentesAsync() });

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    private async Task<(CuentaDePrueba Cuenta, string Cookie)> PersonalConSesionAsync()
    {
        var cuenta = await _escenario.CrearCuentaAsync(Dni, "mesa@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);
        return (cuenta, await _escenario.SesionActivaAsync(cuenta));
    }

    private async Task<object> AceptacionesVigentesAsync()
    {
        var (terminos, datos, declaracion) = await _escenario.TextosAsync();
        return new { terminosNotificacionId = terminos, datosPersonalesId = datos, declaracionJuradaId = declaracion };
    }

    private Task<HttpResponseMessage> ActivarAsync(string cookie, object aceptaciones)
        => _escenario.PedirAsync(HttpMethod.Post, "/cuenta/casilla/activar", ApoyoDeAcceso.SubdominioA, new { aceptaciones }, cookie);
}
