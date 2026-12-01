using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using MesaPartes.Api.IntegrationTests.Instituciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Autenticacion;

namespace MesaPartes.Api.IntegrationTests.Invitaciones;

/// <summary>
/// T087 (corrección): la cookie de una sesión pendiente se emite con la vigencia corta de <c>DuracionDeSesionPendiente</c> (10
/// minutos). Al completar el segundo factor la sesión pasa a activa en el servidor, pero si la cookie no se vuelve a emitir con
/// la vigencia de la sesión activa, el navegador la descarta a los 10 minutos de haberse creado y la siguiente solicitud que
/// modifica datos (por ejemplo, registrar una institución) llega sin sesión: «Su sesión no está activa». Estas pruebas cubren el
/// recorrido completo: activación → segundo factor → POST, con el reloj avanzado más allá de la vigencia de la cookie pendiente.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class CookieDeSesionTrasElSegundoFactorTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Admin = "admin";
    private const string Dni = "70000001";
    private static readonly TimeSpan VigenciaDeLaCookiePendiente = TimeSpan.FromMinutes(10);

    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync() => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task Confirmar_el_segundo_factor_reemite_la_cookie_con_la_vigencia_de_la_sesion_activa_y_el_POST_posterior_funciona()
    {
        var (cookie, activacion) = await ActivarSuperadministradorAsync();
        Assert.True(Expira(activacion) <= _escenario.Reloj.AhoraUtc + VigenciaDeLaCookiePendiente, "La cookie pendiente vive solo 10 minutos.");

        var confirmacion = await ConfirmarSegundoFactorAsync(cookie);

        Assert.Equal(HttpStatusCode.OK, confirmacion.StatusCode);
        var reemitida = Assert.Single(confirmacion.Headers.GetValues("Set-Cookie"), c => c.StartsWith("__Host-mpv_sesion=", StringComparison.Ordinal));
        Assert.Equal(cookie, ValorDe(reemitida));
        Assert.True(
            Expira(reemitida) > _escenario.Reloj.AhoraUtc + VigenciaDeLaCookiePendiente + TimeSpan.FromHours(1),
            "Tras el segundo factor, la cookie debe vivir lo que la sesión activa, no los 10 minutos de la pendiente.");
        AssertAtributosDeSeguridad(reemitida);

        // El navegador habría descartado la cookie pendiente a los 10 minutos: se usa la reemitida, 11 minutos después.
        _escenario.Reloj.Avanzar(TimeSpan.FromMinutes(11));
        var registro = await _escenario.PedirAsync(HttpMethod.Post, "/plataforma/instituciones", Admin, ApoyoDeInstituciones.NuevaInstitucion("josequinones"), cookie);
        Assert.Equal(HttpStatusCode.Created, registro.StatusCode);
        var institucion = (await EscenarioDeInvitaciones.JsonAsync(registro)).GetProperty("id").GetGuid();

        var logotipo = await _escenario.SubirLogotipoAsync(institucion, ApoyoDeInstituciones.Png(64, 64), cookie);
        Assert.Equal(HttpStatusCode.OK, logotipo.StatusCode);
    }

    [Fact]
    public async Task Verificar_el_segundo_factor_al_iniciar_sesion_reemite_la_cookie_con_la_vigencia_de_la_sesion_activa()
    {
        var (cookie, _) = await ActivarSuperadministradorAsync();
        var clave = _claveManual;
        Assert.Equal(HttpStatusCode.OK, (await ConfirmarSegundoFactorAsync(cookie)).StatusCode);

        // Nueva sesión: contraseña correcta y sesión pendiente del segundo factor (cookie de 10 minutos).
        var inicio = await _escenario.PedirAsync(HttpMethod.Post, "/auth/iniciar-sesion", Admin, new { dni = Dni, contrasena = EscenarioDeInvitaciones.Contrasena });
        Assert.Equal(HttpStatusCode.OK, inicio.StatusCode);
        var pendiente = Assert.Single(inicio.Headers.GetValues("Set-Cookie"), c => c.StartsWith("__Host-mpv_sesion=", StringComparison.Ordinal));
        var cookiePendiente = ValorDe(pendiente);

        // El código TOTP no se puede repetir en el mismo paso de 30 segundos.
        _escenario.Reloj.Avanzar(TimeSpan.FromSeconds(31));
        var codigo = Totp.Calcular(Base32.Decodificar(clave), Totp.PasoDe(_escenario.Reloj.AhoraUtc));
        var verificacion = await _escenario.PedirAsync(HttpMethod.Post, "/auth/segundo-factor", Admin, new { codigo }, cookiePendiente);

        Assert.Equal(HttpStatusCode.OK, verificacion.StatusCode);
        var reemitida = Assert.Single(verificacion.Headers.GetValues("Set-Cookie"), c => c.StartsWith("__Host-mpv_sesion=", StringComparison.Ordinal));
        Assert.Equal(cookiePendiente, ValorDe(reemitida));
        Assert.True(Expira(reemitida) > _escenario.Reloj.AhoraUtc + VigenciaDeLaCookiePendiente + TimeSpan.FromHours(1));

        _escenario.Reloj.Avanzar(TimeSpan.FromMinutes(11));
        var registro = await _escenario.PedirAsync(HttpMethod.Post, "/plataforma/instituciones", Admin, ApoyoDeInstituciones.NuevaInstitucion("josequinones"), cookiePendiente);
        Assert.Equal(HttpStatusCode.Created, registro.StatusCode);
    }

    [Fact]
    public async Task Un_codigo_de_segundo_factor_incorrecto_no_reemite_la_cookie()
    {
        var (cookie, _) = await ActivarSuperadministradorAsync();

        var confirmacion = await _escenario.PedirAsync(HttpMethod.Post, "/cuenta/segundo-factor/confirmar", Admin, new { codigo = "000000" }, cookie);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, confirmacion.StatusCode);
        Assert.False(confirmacion.Headers.Contains("Set-Cookie"));
    }

    private string _claveManual = string.Empty;

    /// <summary>Activa al superadministrador con su invitación y deja pendiente la configuración del segundo factor.</summary>
    private async Task<(string Cookie, HttpResponseMessage Activacion)> ActivarSuperadministradorAsync()
    {
        await _escenario.ConfigurarPlataformaAsync("Ana Torres Ríos <ana.torres@plataforma.pe>, beto.salas@plataforma.pe");
        var token = await _escenario.TokenEnviadoAAsync("ana.torres@plataforma.pe");
        var activacion = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", Admin, new
        {
            token, dni = Dni, celular = "987654321", contrasena = EscenarioDeInvitaciones.Contrasena,
        });
        Assert.Equal(HttpStatusCode.Created, activacion.StatusCode);
        var cookie = EscenarioDeInvitaciones.CookieDe(activacion);

        var configuracion = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Post, "/cuenta/segundo-factor", Admin, null, cookie));
        _claveManual = Regex.Replace(configuracion.GetProperty("claveManual").GetString()!, @"\s", string.Empty);
        return (cookie, activacion);
    }

    private Task<HttpResponseMessage> ConfirmarSegundoFactorAsync(string cookie)
    {
        var codigo = Totp.Calcular(Base32.Decodificar(_claveManual), Totp.PasoDe(_escenario.Reloj.AhoraUtc));
        return _escenario.PedirAsync(HttpMethod.Post, "/cuenta/segundo-factor/confirmar", Admin, new { codigo }, cookie);
    }

    private static string ValorDe(string setCookie)
    {
        var sinNombre = setCookie["__Host-mpv_sesion=".Length..];
        return sinNombre[..sinNombre.IndexOf(';', StringComparison.Ordinal)];
    }

    private static DateTimeOffset Expira(HttpResponseMessage respuesta)
        => Expira(respuesta.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("__Host-mpv_sesion=", StringComparison.Ordinal)));

    private static DateTimeOffset Expira(string setCookie)
    {
        var coincidencia = Regex.Match(setCookie, @"expires=([^;]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        Assert.True(coincidencia.Success, "La cookie de sesión debe llevar vencimiento.");
        return DateTimeOffset.Parse(coincidencia.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
    }

    private static void AssertAtributosDeSeguridad(string setCookie)
    {
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", setCookie, StringComparison.OrdinalIgnoreCase);
    }
}
