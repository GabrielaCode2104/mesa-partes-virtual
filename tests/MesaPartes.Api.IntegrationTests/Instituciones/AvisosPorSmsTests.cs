using System.Net;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;

namespace MesaPartes.Api.IntegrationTests.Instituciones;

/// <summary>
/// T379 (FR-287, observación 20) y T470 (enmienda 30, R-232): <c>GET /institucion/actual</c> informa en <c>avisosPorSms</c> si el
/// canal SMS está encendido (<c>Mensajeria:CanalSms</c>, apagado por defecto). Los textos para el administrado mencionan el SMS solo
/// si es verdadero. <c>Mensajeria:AvisosPorSms</c> ya no existe y no cambia nada.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class AvisosPorSmsTests(AccesorioPostgres postgres)
{
    private static async Task<JsonElement> InstitucionActualAsync(EscenarioDeInvitaciones escenario, string subdominio = "invita-a")
    {
        var respuesta = await escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", subdominio);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return await EscenarioDeInvitaciones.JsonAsync(respuesta);
    }

    [Fact]
    public async Task Sin_configurar_el_canal_los_avisos_por_SMS_estan_desactivados()
    {
        await using var escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);

        var institucion = await InstitucionActualAsync(escenario);

        Assert.True(institucion.TryGetProperty("avisosPorSms", out var avisos));
        Assert.Equal(JsonValueKind.False, avisos.ValueKind);
    }

    [Fact]
    public async Task Con_el_canal_SMS_encendido_los_avisos_por_SMS_estan_activos()
    {
        await using var escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, ajustes: c => c["Mensajeria:CanalSms"] = "Encendido");

        var institucion = await InstitucionActualAsync(escenario);

        Assert.Equal(JsonValueKind.True, institucion.GetProperty("avisosPorSms").ValueKind);
    }

    [Fact]
    public async Task Con_el_canal_SMS_apagado_los_avisos_por_SMS_estan_desactivados()
    {
        await using var escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, ajustes: c => c["Mensajeria:CanalSms"] = "Apagado");

        var institucion = await InstitucionActualAsync(escenario);

        Assert.Equal(JsonValueKind.False, institucion.GetProperty("avisosPorSms").ValueKind);
    }

    [Fact]
    public async Task La_antigua_configuracion_AvisosPorSms_ya_no_enciende_los_avisos()
    {
        await using var escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, ajustes: c => c["Mensajeria:AvisosPorSms"] = "true");

        var institucion = await InstitucionActualAsync(escenario);

        Assert.Equal(JsonValueKind.False, institucion.GetProperty("avisosPorSms").ValueKind);
    }

    [Fact]
    public async Task El_indicador_es_el_mismo_para_todas_las_instituciones_porque_hoy_no_hay_ajuste_por_institucion()
    {
        await using var escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, ajustes: c => c["Mensajeria:CanalSms"] = "Encendido");

        var a = await InstitucionActualAsync(escenario, "invita-a");
        var b = await InstitucionActualAsync(escenario, "invita-b");

        Assert.Equal(JsonValueKind.True, a.GetProperty("avisosPorSms").ValueKind);
        Assert.Equal(JsonValueKind.True, b.GetProperty("avisosPorSms").ValueKind);
    }
}
