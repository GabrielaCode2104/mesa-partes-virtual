using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Api.IntegrationTests.Autorizacion;

/// <summary>
/// T212 (FR-025, FR-026 del módulo 1, FR-237): las políticas de autorización del módulo 2 se evalúan en el host real con
/// personas de cada rol y de cada estado de sesión. Fallan hasta que T213 las registre. El superadministrador no entra a nada de
/// este módulo y solo quien tiene una casilla activa puede presentar trámites.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class PoliticasDelModuloDosTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync() => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    /// <summary>Política → roles de una sesión activa que la cumplen (sin contar la de casilla, que depende de datos).</summary>
    public static TheoryData<string, string[]> PoliticasPorRol => new()
    {
        { Politicas.MesaDePartes, [Roles.MesaDePartes] },
        { Politicas.ResponsableDeArea, [Roles.ResponsableDeArea] },
        { Politicas.Director, [Roles.Director] },
        { Politicas.PersonalDeGestion, [Roles.MesaDePartes, Roles.ResponsableDeArea, Roles.Director] },
        { Politicas.AdministradorDeInstitucion, [Roles.AdministradorDeInstitucion] },
    };

    [Theory]
    [MemberData(nameof(PoliticasPorRol))]
    public async Task Cada_politica_de_rol_solo_admite_los_roles_que_le_corresponden_con_sesion_activa(string politica, string[] admitidos)
    {
        foreach (var rol in Roles.Todos)
        {
            var persona = Persona(rol, EstadosDeSesion.Activa);

            var resultado = await AutorizarAsync(persona, politica);

            Assert.Equal(admitidos.Contains(rol), resultado);
        }
    }

    [Theory]
    [MemberData(nameof(PoliticasPorRol))]
    public async Task Una_sesion_pendiente_de_segundo_factor_o_de_configuracion_no_cumple_ninguna_politica(string politica, string[] admitidos)
    {
        foreach (var rol in admitidos)
        {
            Assert.False(await AutorizarAsync(Persona(rol, EstadosDeSesion.PendienteSegundoFactor), politica));
            Assert.False(await AutorizarAsync(Persona(rol, EstadosDeSesion.PendienteConfigurar), politica));
        }
    }

    [Theory]
    [MemberData(nameof(PoliticasPorRol))]
    public async Task El_superadministrador_no_cumple_ninguna_politica_del_modulo(string politica, string[] _)
    {
        Assert.False(await AutorizarAsync(Persona(Roles.Superadministrador, EstadosDeSesion.Activa), politica));
    }

    [Fact]
    public async Task Quien_no_inicio_sesion_no_cumple_ninguna_politica()
    {
        var anonimo = new ClaimsPrincipal(new ClaimsIdentity());

        foreach (var politica in new[] { Politicas.MesaDePartes, Politicas.PersonalDeGestion, Politicas.AdministradorDeInstitucion, Politicas.AdministradoConCasilla })
        {
            Assert.False(await AutorizarAsync(anonimo, politica));
        }
    }

    [Fact]
    public async Task Un_administrado_con_casilla_activa_puede_presentar()
    {
        var usuarioId = await CrearCuentaAsync("60000011", "uno@ejemplo.pe", conCasilla: true);

        Assert.True(await AutorizarAsync(Persona(Roles.Administrado, EstadosDeSesion.Activa, usuarioId), Politicas.AdministradoConCasilla));
    }

    [Fact]
    public async Task Una_cuenta_sin_casilla_no_puede_presentar_aunque_tenga_sesion_activa()
    {
        var usuarioId = await CrearCuentaAsync("60000012", "dos@ejemplo.pe", conCasilla: false);

        Assert.False(await AutorizarAsync(Persona(Roles.Administrado, EstadosDeSesion.Activa, usuarioId), Politicas.AdministradoConCasilla));
    }

    [Fact]
    public async Task Una_casilla_cerrada_no_permite_presentar()
    {
        var usuarioId = await CrearCuentaAsync("60000013", "tres@ejemplo.pe", conCasilla: true, estadoDeCasilla: Casilla.EstadoCerrada);

        Assert.False(await AutorizarAsync(Persona(Roles.Administrado, EstadosDeSesion.Activa, usuarioId), Politicas.AdministradoConCasilla));
    }

    [Fact]
    public async Task El_personal_que_activo_su_casilla_puede_presentar_pero_el_superadministrador_nunca()
    {
        var personal = await CrearCuentaAsync("60000014", "cuatro@ejemplo.pe", conCasilla: true);

        Assert.True(await AutorizarAsync(Persona(Roles.MesaDePartes, EstadosDeSesion.Activa, personal), Politicas.AdministradoConCasilla));
        Assert.False(await AutorizarAsync(Persona(Roles.Superadministrador, EstadosDeSesion.Activa, personal), Politicas.AdministradoConCasilla));
    }

    [Fact]
    public async Task Una_sesion_pendiente_no_permite_presentar_aunque_la_casilla_este_activa()
    {
        var usuarioId = await CrearCuentaAsync("60000015", "cinco@ejemplo.pe", conCasilla: true);

        Assert.False(await AutorizarAsync(Persona(Roles.Administrado, EstadosDeSesion.PendienteSegundoFactor, usuarioId), Politicas.AdministradoConCasilla));
    }

    // ---------- ayudantes ----------

    private ClaimsPrincipal Persona(string rol, string estado, Guid? usuarioId = null)
        => new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, (usuarioId ?? Guid.CreateVersion7()).ToString("D")),
            new Claim(ClaimTypes.Role, rol),
            new Claim(AutenticacionConfiguracion.TipoDeEstado, estado),
            new Claim(AutenticacionConfiguracion.TipoDeInstitucion, _escenario.InstitucionA.ToString("D")),
        ],
        AutenticacionConfiguracion.Esquema, ClaimTypes.Name, ClaimTypes.Role));

    private async Task<bool> AutorizarAsync(ClaimsPrincipal persona, string politica)
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var politicaRegistrada = await ambito.ServiceProvider.GetRequiredService<IAuthorizationPolicyProvider>().GetPolicyAsync(politica);
        Assert.NotNull(politicaRegistrada); // la política debe existir: una inexistente no se evalúa como «denegada»

        var resultado = await ambito.ServiceProvider.GetRequiredService<IAuthorizationService>().AuthorizeAsync(persona, politica);
        return resultado.Succeeded;
    }

    private async Task<Guid> CrearCuentaAsync(string dni, string correo, bool conCasilla, string estadoDeCasilla = Casilla.EstadoActiva)
    {
        var usuarioId = await _escenario.CrearUsuarioAsync(_escenario.InstitucionA, dni, correo);
        if (conCasilla)
        {
            await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
            var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
            var casilla = Casilla.Activar(_escenario.InstitucionA, usuarioId, _escenario.Reloj.AhoraUtc);
            casilla.Estado = estadoDeCasilla;
            db.Set<Casilla>().Add(casilla);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        return usuarioId;
    }
}
