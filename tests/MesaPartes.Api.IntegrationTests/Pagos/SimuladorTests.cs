using MesaPartes.Api.Controladores;
using MesaPartes.Application.Pagos;
using MesaPartes.Infrastructure.Pagos;
using MesaPartes.Infrastructure.Pagos.Simulacion;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace MesaPartes.Api.IntegrationTests.Pagos;

/// <summary>
/// T264 (FR-262, R-210): el simulador de Mercado Pago solo existe en <c>Development</c> y <c>Testing</c>. Con
/// <c>MercadoPago:Modo = Simulado</c> en cualquier otro entorno la aplicación no arranca, y las rutas <c>/dev/mercadopago/*</c>
/// responden 404 como si no existieran. Fallan hasta que T271 y T273 creen el registro, el simulador y su controlador.
/// </summary>
public sealed class SimuladorTests
{
    private sealed class EntornoSimulado(string nombre) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = nombre;

        public string ApplicationName { get; set; } = "MesaPartes.Api";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static IConfiguration Configuracion(string? modo)
        => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["MercadoPago:Modo"] = modo }).Build();

    private static ServiceDescriptor? Registro<T>(IServiceCollection servicios) => servicios.LastOrDefault(d => d.ServiceType == typeof(T));

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Test")]
    public void Con_el_modo_simulado_fuera_de_development_y_testing_la_aplicacion_no_arranca(string entorno)
    {
        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AgregarPagos(Configuracion("Simulado"), entorno));

        Assert.Contains("MercadoPago:Modo", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void En_development_y_testing_el_modo_simulado_registra_la_pasarela_simulada_y_el_simulador(string entorno)
    {
        var servicios = new ServiceCollection().AgregarPagos(Configuracion("Simulado"), entorno);

        Assert.NotNull(Registro<IPasarelaDePagos>(servicios));
        Assert.Contains(servicios, d => d.ServiceType == typeof(PasarelaSimulada));
        Assert.Contains(servicios, d => d.ServiceType == typeof(FirmadorDeWebhooks));
        Assert.NotNull(Registro<ISimuladorDeMercadoPago>(servicios));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void Sin_modo_en_development_y_testing_se_usa_el_simulado(string entorno)
    {
        var servicios = new ServiceCollection().AgregarPagos(Configuracion(null), entorno);

        Assert.NotNull(Registro<ISimuladorDeMercadoPago>(servicios));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Prueba")]
    [InlineData("Produccion")]
    public void Fuera_de_desarrollo_nunca_se_registra_el_simulador(string? modo)
    {
        var servicios = new ServiceCollection().AgregarPagos(Configuracion(modo), "Production");

        Assert.Null(Registro<ISimuladorDeMercadoPago>(servicios));
        Assert.DoesNotContain(servicios, d => d.ServiceType == typeof(PasarelaSimulada) || d.ImplementationType == typeof(PasarelaSimulada));
        Assert.DoesNotContain(servicios, d => d.ServiceType == typeof(FirmadorDeWebhooks) || d.ImplementationType == typeof(FirmadorDeWebhooks));
    }

    [Fact]
    public void Un_modo_desconocido_no_arranca()
    {
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AgregarPagos(Configuracion("Real"), "Development"));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Test")]
    public async Task Las_rutas_dev_mercadopago_responden_404_fuera_de_development_y_testing(string entorno)
    {
        var controlador = new DevMercadoPagoController(new EntornoSimulado(entorno), simulador: null);

        Assert.IsType<NotFoundResult>(controlador.PaginaDePago("ORD001"));
        Assert.IsType<NotFoundResult>(await controlador.SimularAsync(new SimulacionDeWebhook("ORD001", "aprobado", null, null), CancellationToken.None));
    }
}
