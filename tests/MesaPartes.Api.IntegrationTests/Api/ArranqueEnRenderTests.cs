using System.Net;
using MesaPartes.Api.Configuracion;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace MesaPartes.Api.IntegrationTests.Api;

/// <summary>
/// T451 (enmienda 24, R-227): la API escucha en el puerto que Render indica en <c>PORT</c> y responde <c>/alive</c> en todos
/// los entornos, sin consultar dependencias; <c>/health</c> sigue solo en desarrollo. Sin base de datos.
/// </summary>
public sealed class ArranqueEnRenderTests
{
    private static IConfiguration Configuracion(string? puerto)
        => new ConfigurationBuilder()
            .AddInMemoryCollection(puerto is null ? [] : new Dictionary<string, string?> { ["PORT"] = puerto })
            .Build();

    // ---------- Puerto ----------

    [Theory]
    [InlineData("10000", "http://0.0.0.0:10000")]
    [InlineData(" 8080 ", "http://0.0.0.0:8080")]
    [InlineData("1", "http://0.0.0.0:1")]
    [InlineData("65535", "http://0.0.0.0:65535")]
    public void Con_PORT_la_API_escucha_en_todas_las_interfaces_en_ese_puerto(string puerto, string esperada)
    {
        Assert.Equal(esperada, PuertoDelHospedaje.Url(Configuracion(puerto)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Sin_PORT_se_conserva_lo_que_fije_el_hospedaje(string? puerto)
    {
        Assert.Null(PuertoDelHospedaje.Url(Configuracion(puerto)));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("65536")]
    [InlineData("-1")]
    [InlineData("diez mil")]
    [InlineData("10000;rm")]
    public void Un_PORT_que_no_es_un_puerto_detiene_el_arranque_nombrando_la_variable(string puerto)
    {
        var excepcion = Assert.Throws<InvalidOperationException>(() => PuertoDelHospedaje.Url(Configuracion(puerto)));

        Assert.Contains("PORT", excepcion.Message, StringComparison.Ordinal);
    }

    // ---------- Rutas de salud ----------

    private static async Task<(HttpStatusCode Vida, HttpStatusCode Salud)> ConsultarAsync(string entorno)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = entorno });
        builder.WebHost.UseTestServer();
        builder.AddServiceDefaults();
        await using var app = builder.Build();
        app.MapDefaultEndpoints();
        await app.StartAsync(TestContext.Current.CancellationToken);

        using var cliente = app.GetTestClient();
        var vida = await cliente.GetAsync(new Uri("/alive", UriKind.Relative), TestContext.Current.CancellationToken);
        var salud = await cliente.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);
        await app.StopAsync(TestContext.Current.CancellationToken);
        return (vida.StatusCode, salud.StatusCode);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task Fuera_de_desarrollo_alive_responde_200_y_health_no_existe(string entorno)
    {
        var (vida, salud) = await ConsultarAsync(entorno);

        Assert.Equal(HttpStatusCode.OK, vida);
        Assert.Equal(HttpStatusCode.NotFound, salud);
    }

    [Fact]
    public async Task En_desarrollo_responden_las_dos_rutas()
    {
        var (vida, salud) = await ConsultarAsync("Development");

        Assert.Equal(HttpStatusCode.OK, vida);
        Assert.Equal(HttpStatusCode.OK, salud);
    }
}
