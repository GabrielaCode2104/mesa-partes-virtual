using MesaPartes.Api.Controladores;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Infrastructure.Mensajeria.Falsos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace MesaPartes.Api.IntegrationTests.Mensajeria;

/// <summary>T053: <c>GET /dev/mensajes</c> solo existe en <c>Development</c>.</summary>
public sealed class DesarrolloControllerTests
{
    private sealed class EntornoSimulado(string nombre) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = nombre;

        public string ApplicationName { get; set; } = "MesaPartes.Api";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static BuzonDeMensajesFalsos BuzonConDosMensajes()
    {
        var buzon = new BuzonDeMensajesFalsos();
        var inicio = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        buzon.Agregar(new MensajeCapturado(CanalDeMensaje.Correo, "a@ejemplo.pe", "Asunto", "Primero", inicio));
        buzon.Agregar(new MensajeCapturado(CanalDeMensaje.Sms, "987654321", null, "Segundo", inicio.AddMinutes(1)));
        return buzon;
    }

    [Fact]
    public void En_desarrollo_devuelve_los_mensajes_del_mas_reciente_al_mas_antiguo()
    {
        var controlador = new DesarrolloController(new EntornoSimulado(Environments.Development), BuzonConDosMensajes());

        var respuesta = controlador.ObtenerMensajes();

        var ok = Assert.IsType<OkObjectResult>(respuesta.Result);
        var mensajes = Assert.IsAssignableFrom<IReadOnlyList<MensajeCapturado>>(ok.Value);
        Assert.Equal(["Segundo", "Primero"], mensajes.Select(m => m.Texto));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Test")]
    public void Fuera_de_desarrollo_responde_404_y_no_revela_los_mensajes(string entorno)
    {
        var controlador = new DesarrolloController(new EntornoSimulado(entorno), BuzonConDosMensajes());

        Assert.IsType<NotFoundResult>(controlador.ObtenerMensajes().Result);
    }

    [Fact]
    public void El_endpoint_no_se_documenta_en_el_contrato()
    {
        var atributo = typeof(DesarrolloController).GetCustomAttributes(typeof(ApiExplorerSettingsAttribute), false);

        Assert.True(((ApiExplorerSettingsAttribute)Assert.Single(atributo)).IgnoreApi);
    }

    [Fact]
    public void El_buzon_limpia_sus_mensajes()
    {
        var buzon = BuzonConDosMensajes();

        buzon.Limpiar();

        Assert.Empty(buzon.Mensajes);
    }
}
