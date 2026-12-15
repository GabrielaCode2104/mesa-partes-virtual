using System.Net;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Api.IntegrationTests.Autenticacion;

/// <summary>
/// T520 (FR-334, R-237): «Mi cuenta» del superadministrador en el host de la plataforma, que no tiene institución, con la API real
/// y PostgreSQL real. T512 solo se probó con una API simulada y en producción <c>GET /cuenta</c> respondía 500, porque la consulta
/// de la casilla pasaba por el filtro de institución, que en el ámbito de plataforma lanza excepción.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class CuentaDePlataformaTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Dni = "40000777";
    private const string Correo = "super.admin@ejemplo.pe";

    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync()
        => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task El_superadministrador_ve_su_cuenta_en_el_host_de_la_plataforma_sin_area_ni_casilla()
    {
        var creada = await _escenario.CrearCuentaAsync(Dni, Correo, conSegundoFactor: true, superadministrador: true);
        var cookie = await _escenario.SesionActivaAsync(creada);

        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, "/cuenta", ApoyoDeAcceso.Plataforma, null, cookie);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var cuenta = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal(Roles.Superadministrador, cuenta.GetProperty("roles")[0].GetString());
        Assert.True(cuenta.GetProperty("segundoFactorActivo").GetBoolean());
        Assert.True(cuenta.GetProperty("segundoFactorObligatorio").GetBoolean());
        Assert.False(cuenta.GetProperty("tieneCasilla").GetBoolean());
        // El área solo existe para el personal: el contrato la omite o la envía nula.
        Assert.True(!cuenta.TryGetProperty("areaNombre", out var area) || area.ValueKind == System.Text.Json.JsonValueKind.Null);
        var texto = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(Dni, texto, StringComparison.Ordinal);
        Assert.DoesNotContain(Correo, texto, StringComparison.Ordinal);
    }
}
