using System.Net;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;

namespace MesaPartes.Api.IntegrationTests.Instituciones;

/// <summary>
/// T379 (FR-287, observación 20): <c>GET /institucion/actual</c> informa en <c>avisosPorSms</c> si el despliegue activa los avisos por
/// SMS (<c>Mensajeria:AvisosPorSms</c>, falso por defecto). Los textos para el administrado mencionan el SMS solo si es verdadero.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class AvisosPorSmsTests(AccesorioPostgres postgres)
{
    private static async Task<JsonElement> InstitucionActualAsync(EscenarioDeInvitaciones escenario)
    {
        var respuesta = await escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "invita-a");
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return await EscenarioDeInvitaciones.JsonAsync(respuesta);
    }

    [Fact]
    public async Task Sin_configurar_los_avisos_por_SMS_estan_desactivados()
    {
        await using var escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);

        var institucion = await InstitucionActualAsync(escenario);

        Assert.True(institucion.TryGetProperty("avisosPorSms", out var avisos));
        Assert.Equal(JsonValueKind.False, avisos.ValueKind);
    }

    [Fact]
    public async Task Con_Mensajeria_AvisosPorSms_verdadero_los_avisos_por_SMS_estan_activos()
    {
        await using var escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, ajustes: c => c["Mensajeria:AvisosPorSms"] = "true");

        var institucion = await InstitucionActualAsync(escenario);

        Assert.Equal(JsonValueKind.True, institucion.GetProperty("avisosPorSms").ValueKind);
    }

    [Fact]
    public async Task Con_Mensajeria_AvisosPorSms_falso_los_avisos_por_SMS_estan_desactivados()
    {
        await using var escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, ajustes: c => c["Mensajeria:AvisosPorSms"] = "false");

        var institucion = await InstitucionActualAsync(escenario);

        Assert.Equal(JsonValueKind.False, institucion.GetProperty("avisosPorSms").ValueKind);
    }

    [Fact]
    public async Task El_indicador_es_el_mismo_para_todas_las_instituciones_porque_hoy_no_hay_ajuste_por_institucion()
    {
        await using var escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, ajustes: c => c["Mensajeria:AvisosPorSms"] = "true");

        var a = await EscenarioDeInvitaciones.JsonAsync(await escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "invita-a"));
        var b = await EscenarioDeInvitaciones.JsonAsync(await escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "invita-b"));

        Assert.Equal(JsonValueKind.True, a.GetProperty("avisosPorSms").ValueKind);
        Assert.Equal(JsonValueKind.True, b.GetProperty("avisosPorSms").ValueKind);
    }
}
