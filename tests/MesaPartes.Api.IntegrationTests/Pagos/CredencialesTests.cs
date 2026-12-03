using System.Net;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Pagos;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Pagos.Simulacion;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Api.IntegrationTests.Pagos;

/// <summary>
/// T263 (FR-223, RNF-18, RNF-19, SC-207): <c>guardarCredencialesDePago</c> y <c>obtenerEstadoDeCredencialesDePago</c> por la API
/// real. Se verifican con la pasarela (simulada aquí), se guardan cifradas, nunca se devuelven (solo el modo y los últimos 4
/// caracteres), solo el administrador de la institución las ve o cambia y la auditoría no guarda valores. El aislamiento de las
/// tablas está en <c>Aislamiento/PagosAislamientoTests</c>.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class CredencialesTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Ruta = "/admin/pagos/credenciales";
    private const string Token = "APP_USR-1234567890-token-de-credenciales-7f3e";
    private const string Secreto = "firma-secreta-de-credenciales";

    private EscenarioDeInvitaciones _escenario = null!;
    private string _administrador = null!;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);
        _administrador = await SesionAsync("61000001", "admin.credenciales@ejemplo.pe", Roles.AdministradorDeInstitucion);
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task Sin_credenciales_el_estado_dice_que_no_estan_configuradas_y_muestra_la_direccion_de_notificacion()
    {
        var respuesta = await PedirAsync(HttpMethod.Get, null, _administrador);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.False(cuerpo.GetProperty("configuradas").GetBoolean());
        Assert.Contains("/pagos/notificaciones/mercadopago", cuerpo.GetProperty("urlDeNotificacion").GetString(), StringComparison.Ordinal);
        Assert.Contains(ApoyoDeAcceso.SubdominioA, cuerpo.GetProperty("urlDeNotificacion").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Guardar_verifica_cifra_audita_sin_valores_y_nunca_devuelve_el_token_ni_el_secreto()
    {
        var guardar = await GuardarAsync(Token, Secreto, ModoDePago.Prueba);
        var estado = await PedirAsync(HttpMethod.Get, null, _administrador);

        foreach (var respuesta in new[] { guardar, estado })
        {
            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
            var texto = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.DoesNotContain(Token, texto, StringComparison.Ordinal);
            Assert.DoesNotContain(Secreto, texto, StringComparison.Ordinal);
            Assert.DoesNotContain("APP_USR", texto, StringComparison.Ordinal);
            var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
            Assert.True(cuerpo.GetProperty("configuradas").GetBoolean());
            Assert.Equal(ModoDePago.Prueba, cuerpo.GetProperty("modo").GetString());
            Assert.Equal("7f3e", cuerpo.GetProperty("tokenFin").GetString());
            Assert.Equal(JsonValueKind.String, cuerpo.GetProperty("verificadasEn").ValueKind);
        }

        // Cifradas en la base (columnas bytea): ni el token ni el secreto en claro.
        Assert.Equal(1, await ContarAsync("SELECT count(*) FROM credenciales_pago"));
        Assert.Equal(0, await ContarAsync("SELECT count(*) FROM credenciales_pago WHERE position(convert_to('APP_USR', 'UTF8') in access_token) > 0"));
        Assert.Equal(0, await ContarAsync($"SELECT count(*) FROM credenciales_pago WHERE position(convert_to('{Secreto}', 'UTF8') in webhook_secret) > 0"));

        // Auditada una vez, sin valores en ninguna columna.
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = '{CatalogoDeAcciones.CredencialesPagoActualizadas}'"));
        Assert.Equal(0, await ContarAsync($"SELECT count(*) FROM auditoria a WHERE a::text LIKE '%APP_USR%' OR a::text LIKE '%{Secreto}%'"));
    }

    [Fact]
    public async Task Guardar_de_nuevo_rota_las_credenciales_en_la_misma_fila()
    {
        Assert.Equal(HttpStatusCode.OK, (await GuardarAsync(Token, Secreto, ModoDePago.Prueba)).StatusCode);

        var rotar = await GuardarAsync("APP_USR-otro-token-de-produccion-a1b2", "otra-firma-secreta", ModoDePago.Produccion);

        Assert.Equal(HttpStatusCode.OK, rotar.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(rotar);
        Assert.Equal(ModoDePago.Produccion, cuerpo.GetProperty("modo").GetString());
        Assert.Equal("a1b2", cuerpo.GetProperty("tokenFin").GetString());
        Assert.Equal(1, await ContarAsync("SELECT count(*) FROM credenciales_pago WHERE token_fin = 'a1b2' AND modo = 'produccion'"));
        Assert.Equal(2, await ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = '{CatalogoDeAcciones.CredencialesPagoActualizadas}'"));
    }

    [Theory]
    [InlineData("corto", Secreto, ModoDePago.Prueba)]
    [InlineData(Token, "", ModoDePago.Prueba)]
    [InlineData(Token, Secreto, ModoDePago.Simulado)]
    [InlineData(Token, Secreto, "otro")]
    public async Task Valores_no_validos_responden_422_credenciales_pago_invalidas_sin_guardar_nada(string token, string secreto, string modo)
    {
        var respuesta = await GuardarAsync(token, secreto, modo);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("credenciales_pago_invalidas", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString());
        Assert.Equal(0, await ContarAsync("SELECT count(*) FROM credenciales_pago"));
    }

    [Fact]
    public async Task Si_Mercado_Pago_no_responde_al_verificar_devuelve_503_y_no_guarda_nada()
    {
        var pasarela = _escenario.Servicios.GetRequiredService<PasarelaSimulada>();
        pasarela.Caida = true;
        HttpResponseMessage respuesta;
        try
        {
            respuesta = await GuardarAsync(Token, Secreto, ModoDePago.Prueba);
        }
        finally
        {
            pasarela.Caida = false;
        }

        Assert.Equal(HttpStatusCode.ServiceUnavailable, respuesta.StatusCode);
        Assert.Equal("pasarela_no_disponible", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString());
        Assert.Equal(0, await ContarAsync("SELECT count(*) FROM credenciales_pago"));
        Assert.Equal(0, await ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = '{CatalogoDeAcciones.CredencialesPagoActualizadas}'"));
    }

    [Fact]
    public async Task Solo_el_administrador_de_la_institucion_ve_o_cambia_las_credenciales()
    {
        Assert.Equal(HttpStatusCode.OK, (await GuardarAsync(Token, Secreto, ModoDePago.Prueba)).StatusCode);
        var director = await SesionAsync("61000002", "director.credenciales@ejemplo.pe", Roles.Director);
        var mesaDePartes = await SesionAsync("61000003", "mesa.credenciales@ejemplo.pe", Roles.MesaDePartes);
        var administrado = await SesionAsync("61000004", "administrado.credenciales@ejemplo.pe", null);

        foreach (var cookie in new[] { director, mesaDePartes, administrado })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(HttpMethod.Get, null, cookie)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await GuardarAsync("APP_USR-intruso-0000", "intruso", ModoDePago.Prueba, cookie)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await PedirAsync(HttpMethod.Get, null, null)).StatusCode);
        Assert.Equal(1, await ContarAsync("SELECT count(*) FROM credenciales_pago WHERE token_fin = '7f3e'"));
    }

    [Fact]
    public async Task El_administrador_de_otra_institucion_no_ve_las_credenciales_de_A()
    {
        Assert.Equal(HttpStatusCode.OK, (await GuardarAsync(Token, Secreto, ModoDePago.Prueba)).StatusCode);
        var cuentaB = await _escenario.CrearCuentaAsync(
            "61000005", "admin.b.credenciales@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion, institucion: _escenario.InstitucionB);
        var cookieB = await _escenario.SesionActivaAsync(cuentaB);

        // En su propia institución no hay credenciales configuradas: no ve las de A.
        var enB = await _escenario.PedirAsync(HttpMethod.Get, Ruta, ApoyoDeAcceso.SubdominioB, null, cookieB);
        Assert.Equal(HttpStatusCode.OK, enB.StatusCode);
        Assert.False((await EscenarioDeInvitaciones.JsonAsync(enB)).GetProperty("configuradas").GetBoolean());

        // Su sesión no sirve en el subdominio de A.
        var enA = await PedirAsync(HttpMethod.Get, null, cookieB);
        Assert.Contains(enA.StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
    }

    // ---------- apoyo ----------

    private async Task<string> SesionAsync(string dni, string correo, string? rol)
    {
        var cuenta = await _escenario.CrearCuentaAsync(dni, correo, conSegundoFactor: rol is not null, rolDePersonal: rol);
        return await _escenario.SesionActivaAsync(cuenta);
    }

    private Task<HttpResponseMessage> GuardarAsync(string token, string secreto, string modo, string? cookie = null)
        => PedirAsync(HttpMethod.Put, new { accessToken = token, webhookSecret = secreto, modo }, cookie ?? _administrador);

    private Task<HttpResponseMessage> PedirAsync(HttpMethod metodo, object? cuerpo, string? cookie)
        => _escenario.PedirAsync(metodo, Ruta, ApoyoDeAcceso.SubdominioA, cuerpo, cookie);

    private Task<long> ContarAsync(string sql) => _escenario.ContarAsync(sql);
}
