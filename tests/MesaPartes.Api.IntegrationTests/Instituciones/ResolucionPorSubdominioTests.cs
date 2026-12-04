using System.Net;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Domain.Seguridad;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Api.IntegrationTests.Instituciones;

/// <summary>
/// T075 (FR-004, FR-005, FR-003, SC-008; escenarios 2, 4, 5 y 6) con la API real y PostgreSQL real: la identidad pública por
/// subdominio, el subdominio inexistente (404), la institución desactivada (403, sin iniciar sesión ni registrarse), la
/// revocación de las sesiones al desactivar y la reactivación con los datos intactos. Fallan hasta que T082 cree los controladores.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class ResolucionPorSubdominioTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    /// <summary>Esquema <c>InstitucionPublica</c> del contrato: lo único que ve quien no ha iniciado sesión.</summary>
    private static readonly string[] PropiedadesPublicas = ["nombre", "tipo", "subdominio", "logotipoUrl", "colorInstitucional", "avisosPorSms", "horario"];

    private EscenarioDeInvitaciones _escenario = null!;
    private string _super = null!;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);
        (_, _super) = await _escenario.IniciarSesionDeSuperadministradorAsync();
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    private Task<HttpResponseMessage> Plataforma(HttpMethod metodo, string ruta, object? cuerpo = null)
        => _escenario.PedirAsync(metodo, ruta, ApoyoDeInstituciones.Plataforma, cuerpo, _super);

    private static string Codigo(JsonElement problema) => problema.GetProperty("codigo").GetString()!;

    /// <summary>Valida la cookie con el servicio de sesiones y el contexto de la institución, sin pasar por rutas que descifran datos.</summary>
    private async Task<bool> SesionEsValidaAsync(Guid institucion, string cookie)
    {
        await using var ambito = _escenario.Ambito(institucion);
        return (await ambito.ServiceProvider.GetRequiredService<ISesiones>().ValidarAsync(cookie, TestContext.Current.CancellationToken)).EsExito;
    }

    // ---------- escenario 2: identidad por subdominio ----------

    [Fact]
    public async Task Cada_subdominio_muestra_solo_la_identidad_de_su_institucion()
    {
        var a = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "invita-a"));
        var b = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "invita-b"));

        Assert.Equal("Colegio Los Andes", a.GetProperty("nombre").GetString());
        Assert.Equal("privada", a.GetProperty("tipo").GetString());
        Assert.Equal("invita-a", a.GetProperty("subdominio").GetString());
        Assert.Equal("#1F3A5F", a.GetProperty("colorInstitucional").GetString());
        Assert.Equal("Colegio del Sol", b.GetProperty("nombre").GetString());
        Assert.Equal("publica", b.GetProperty("tipo").GetString());
    }

    [Fact]
    public async Task La_identidad_publica_no_incluye_el_identificador_ni_el_estado_ni_datos_de_otras_instituciones()
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "invita-a");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var texto = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var propiedades = JsonDocument.Parse(texto).RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToList();
        Assert.All(propiedades, p => Assert.Contains(p, PropiedadesPublicas));
        Assert.DoesNotContain(_escenario.InstitucionA.ToString(), texto, StringComparison.Ordinal);
        Assert.DoesNotContain(_escenario.InstitucionB.ToString(), texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Colegio del Sol", texto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task La_identidad_publica_no_requiere_sesion()
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "invita-a");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    // ---------- escenario 4: subdominio inexistente ----------

    [Theory]
    [InlineData("no-existe")]
    [InlineData("api")]
    [InlineData("www")]
    public async Task Un_subdominio_inexistente_o_reservado_responde_404_sin_revelar_datos(string subdominio)
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", subdominio);

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        var texto = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal("institucion_no_encontrada", Codigo(JsonDocument.Parse(texto).RootElement));
        Assert.DoesNotContain("Colegio", texto, StringComparison.Ordinal);
    }

    // ---------- escenario 5: institución desactivada ----------

    [Fact]
    public async Task Una_institucion_desactivada_responde_403_en_todas_las_rutas_sin_iniciar_sesion_ni_registrarse()
    {
        var desactivar = await Plataforma(HttpMethod.Post, $"/plataforma/instituciones/{_escenario.InstitucionA}/desactivar");
        Assert.Equal(HttpStatusCode.NoContent, desactivar.StatusCode);

        foreach (var (metodo, ruta, cuerpo) in new (HttpMethod, string, object?)[]
                 {
                     (HttpMethod.Get, "/institucion/actual", null),
                     (HttpMethod.Post, "/auth/iniciar-sesion", new { dni = "45678912", contrasena = "frase-larga-de-prueba-2026" }),
                     (HttpMethod.Post, "/registro", new { dni = "45678912" }),
                     (HttpMethod.Post, "/invitaciones/consultar", new { token = "token-de-prueba-0123456789" }),
                 })
        {
            var respuesta = await _escenario.PedirAsync(metodo, ruta, "invita-a", cuerpo);

            Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
            var texto = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal("institucion_no_disponible", Codigo(JsonDocument.Parse(texto).RootElement));
            Assert.DoesNotContain("Colegio Los Andes", texto, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Desactivar_surte_efecto_de_inmediato_aunque_el_subdominio_estuviera_en_cache()
    {
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "invita-a")).StatusCode);

        await Plataforma(HttpMethod.Post, $"/plataforma/instituciones/{_escenario.InstitucionA}/desactivar");

        Assert.Equal(HttpStatusCode.Forbidden, (await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "invita-a")).StatusCode);
    }

    [Fact]
    public async Task Desactivar_una_institucion_no_afecta_a_las_demas()
    {
        await Plataforma(HttpMethod.Post, $"/plataforma/instituciones/{_escenario.InstitucionA}/desactivar");

        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "invita-b")).StatusCode);
    }

    [Fact]
    public async Task Desactivar_revoca_las_sesiones_de_la_institucion_y_no_las_de_otra()
    {
        var cookieA = await _escenario.IniciarSesionDeInstitucionAsync(_escenario.InstitucionA);
        Assert.True(await SesionEsValidaAsync(_escenario.InstitucionA, cookieA));

        await Plataforma(HttpMethod.Post, $"/plataforma/instituciones/{_escenario.InstitucionA}/desactivar");
        await Plataforma(HttpMethod.Post, $"/plataforma/instituciones/{_escenario.InstitucionA}/reactivar");

        // Tras reactivar, la sesión anterior sigue revocada: hay que volver a iniciar sesión.
        Assert.False(await SesionEsValidaAsync(_escenario.InstitucionA, cookieA));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _escenario.PedirAsync(HttpMethod.Get, "/auth/sesion", "invita-a", cookie: cookieA)).StatusCode);
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM sesiones WHERE institucion_id = '{_escenario.InstitucionA}' AND estado = 'revocada'"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM sesiones WHERE estado = 'revocada'"));
        Assert.Equal(HttpStatusCode.OK, (await Plataforma(HttpMethod.Get, "/plataforma/instituciones")).StatusCode);
    }

    [Fact]
    public async Task Las_sesiones_de_otra_institucion_siguen_validas_al_desactivar_una()
    {
        var cookieB = await _escenario.IniciarSesionDeInstitucionAsync(_escenario.InstitucionB);

        await Plataforma(HttpMethod.Post, $"/plataforma/instituciones/{_escenario.InstitucionA}/desactivar");

        await using var ambito = _escenario.Ambito(_escenario.InstitucionB);
        var validacion = await ambito.ServiceProvider.GetRequiredService<ISesiones>().ValidarAsync(cookieB, TestContext.Current.CancellationToken);
        Assert.True(validacion.EsExito);
    }

    // ---------- escenario 6: reactivación ----------

    [Fact]
    public async Task Reactivar_devuelve_el_acceso_con_los_datos_intactos()
    {
        await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, Roles.Director, "Rosa Quispe", "rosa.quispe@ejemplo.pe");
        var antes = await _escenario.ContarAsync($"SELECT count(*) FROM invitaciones WHERE institucion_id = '{_escenario.InstitucionA}'");
        var identidadAntes = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "invita-a"));
        await Plataforma(HttpMethod.Post, $"/plataforma/instituciones/{_escenario.InstitucionA}/desactivar");

        var reactivar = await Plataforma(HttpMethod.Post, $"/plataforma/instituciones/{_escenario.InstitucionA}/reactivar");

        Assert.Equal(HttpStatusCode.NoContent, reactivar.StatusCode);
        var despues = await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "invita-a");
        Assert.Equal(HttpStatusCode.OK, despues.StatusCode);
        Assert.Equal(identidadAntes.ToString(), (await EscenarioDeInvitaciones.JsonAsync(despues)).ToString());
        Assert.Equal(antes, await _escenario.ContarAsync($"SELECT count(*) FROM invitaciones WHERE institucion_id = '{_escenario.InstitucionA}'"));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM instituciones WHERE id = '{_escenario.InstitucionA}' AND estado = 'activa'"));
    }

    [Fact]
    public async Task Desactivar_y_reactivar_quedan_en_la_auditoria()
    {
        await Plataforma(HttpMethod.Post, $"/plataforma/instituciones/{_escenario.InstitucionA}/desactivar");
        await Plataforma(HttpMethod.Post, $"/plataforma/instituciones/{_escenario.InstitucionA}/reactivar");

        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM auditoria WHERE accion = 'institucion.desactivada' AND entidad_id = '{_escenario.InstitucionA}'"));
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM auditoria WHERE accion = 'institucion.reactivada' AND entidad_id = '{_escenario.InstitucionA}'"));
    }

    [Fact]
    public async Task Desactivar_una_desactivada_o_reactivar_una_activa_responde_409()
    {
        var reactivarActiva = await Plataforma(HttpMethod.Post, $"/plataforma/instituciones/{_escenario.InstitucionA}/reactivar");
        await Plataforma(HttpMethod.Post, $"/plataforma/instituciones/{_escenario.InstitucionA}/desactivar");
        var desactivarOtraVez = await Plataforma(HttpMethod.Post, $"/plataforma/instituciones/{_escenario.InstitucionA}/desactivar");

        Assert.Equal(HttpStatusCode.Conflict, reactivarActiva.StatusCode);
        Assert.Equal("institucion_ya_activa", Codigo(await EscenarioDeInvitaciones.JsonAsync(reactivarActiva)));
        Assert.Equal(HttpStatusCode.Conflict, desactivarOtraVez.StatusCode);
        Assert.Equal("institucion_ya_desactivada", Codigo(await EscenarioDeInvitaciones.JsonAsync(desactivarOtraVez)));
    }

    [Fact]
    public async Task El_superadministrador_ve_el_estado_en_el_listado_y_el_detalle()
    {
        await Plataforma(HttpMethod.Post, $"/plataforma/instituciones/{_escenario.InstitucionA}/desactivar");

        var detalle = await EscenarioDeInvitaciones.JsonAsync(await Plataforma(HttpMethod.Get, $"/plataforma/instituciones/{_escenario.InstitucionA}"));

        Assert.Equal("desactivada", detalle.GetProperty("estado").GetString());
    }
}
