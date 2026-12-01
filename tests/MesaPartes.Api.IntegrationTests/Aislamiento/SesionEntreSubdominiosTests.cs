using System.Net;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using static MesaPartes.Api.IntegrationTests.Registro.ApoyoDeRegistro;

namespace MesaPartes.Api.IntegrationTests.Aislamiento;

/// <summary>
/// T105, escenario 2 (FR-018, FR-033, FR-043, RNF-13) con la API real y PostgreSQL real: una sesión de la institución A no
/// autentica en B ni en la plataforma, la cookie <c>__Host-</c> no lleva el atributo <c>Domain</c> (así el navegador no la
/// comparte entre subdominios) y el superadministrador no inicia sesión desde el subdominio de una institución ni su sesión
/// sirve en ellas.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class SesionEntreSubdominiosTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string DniDelSuperadministrador = "40000099";

    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync() => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    private async Task<HttpResponseMessage> RegistrarAsync(string subdominio)
    {
        var registro = await RegistroIdAsync(await _escenario.IniciarAsync(new Datos(), subdominio));
        var (correo, celular) = await _escenario.CodigosAsync();
        var respuesta = await _escenario.VerificarAsync(registro, correo, celular, subdominio);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return respuesta;
    }

    private async Task CrearSuperadministradorAsync()
    {
        await using var ambito = _escenario.Ambito(null);
        var indices = ambito.ServiceProvider.GetRequiredService<CalculadorDeIndiceCiego>();
        var correo = $"{DniDelSuperadministrador}@ejemplo.pe";
        var usuario = new Usuario
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = null,
            UserName = indices.DeDni(DniDelSuperadministrador),
            CorreoIdx = indices.DeCorreo(correo),
            Dni = DniDelSuperadministrador,
            Correo = correo,
            Celular = "987654321",
            Nombres = "Rosa Quispe",
            EsSuperadministrador = true,
            CorreoVerificado = true,
            CelularVerificado = true,
            CreadoEn = _escenario.Reloj.AhoraUtc,
        };
        var creado = await ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>().CreateAsync(usuario, EscenarioDeInvitaciones.Contrasena);
        Assert.True(creado.Succeeded, string.Join(", ", creado.Errors.Select(e => e.Code)));
    }

    [Fact]
    public async Task Una_sesion_de_la_institucion_A_no_autentica_en_B_ni_en_la_plataforma()
    {
        var cookie = EscenarioDeInvitaciones.CookieDe(await RegistrarAsync(Subdominio));

        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(HttpMethod.Get, "/auth/sesion", Subdominio, cookie: cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _escenario.PedirAsync(HttpMethod.Get, "/auth/sesion", OtroSubdominio, cookie: cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _escenario.PedirAsync(HttpMethod.Get, "/auth/sesion", "admin", cookie: cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _escenario.PedirAsync(HttpMethod.Get, "/casilla", OtroSubdominio, cookie: cookie)).StatusCode);
    }

    [Fact]
    public async Task La_cookie_de_sesion_lleva_el_prefijo_Host_y_ningun_atributo_Domain()
    {
        var respuesta = await RegistrarAsync(Subdominio);

        var cookie = Assert.Single(respuesta.Headers.GetValues("Set-Cookie"), c => c.StartsWith("__Host-mpv_sesion=", StringComparison.Ordinal));
        Assert.DoesNotContain("domain=", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task El_superadministrador_no_inicia_sesion_desde_el_subdominio_de_una_institucion_y_su_sesion_no_sirve_en_ellas()
    {
        await CrearSuperadministradorAsync();
        var credenciales = new { dni = DniDelSuperadministrador, contrasena = EscenarioDeInvitaciones.Contrasena };

        var desdeUnaInstitucion = await _escenario.PedirAsync(HttpMethod.Post, "/auth/iniciar-sesion", Subdominio, credenciales);
        var desdeLaPlataforma = await _escenario.PedirAsync(HttpMethod.Post, "/auth/iniciar-sesion", "admin", credenciales);

        Assert.Equal(HttpStatusCode.Unauthorized, desdeUnaInstitucion.StatusCode);
        Assert.Equal("credenciales_invalidas", (await EscenarioDeInvitaciones.JsonAsync(desdeUnaInstitucion)).GetProperty("codigo").GetString());
        Assert.Equal(HttpStatusCode.OK, desdeLaPlataforma.StatusCode);

        var cookie = EscenarioDeInvitaciones.CookieDe(desdeLaPlataforma);
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(HttpMethod.Get, "/auth/sesion", "admin", cookie: cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _escenario.PedirAsync(HttpMethod.Get, "/auth/sesion", Subdominio, cookie: cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _escenario.PedirAsync(HttpMethod.Get, "/auth/sesion", OtroSubdominio, cookie: cookie)).StatusCode);
    }
}
