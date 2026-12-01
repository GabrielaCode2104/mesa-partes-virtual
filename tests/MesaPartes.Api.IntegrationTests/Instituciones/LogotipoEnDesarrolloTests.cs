using System.Net;
using MesaPartes.Api.Controladores;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;

namespace MesaPartes.Api.IntegrationTests.Instituciones;

/// <summary>
/// T081 (corrección, P060): en desarrollo el logotipo de una institución se sirve en el mismo origen y a través del Worker, como
/// <c>/api</c>. Antes la API entregaba <c>https://static.{dominio base}/…</c>, un dominio que no existe en local y que la política de
/// contenido del Worker tampoco admite (<c>img-src 'self' blob: https://static.mesadepartesvirtual.win</c>), así que la imagen salía
/// rota aunque la vista previa del registro la mostraba. Cubre el recorrido registro con logotipo → identidad pública → imagen.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class LogotipoEnDesarrolloTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private EscenarioDeInvitaciones _escenario = null!;
    private string _super = null!;

    public async ValueTask InitializeAsync()
    {
        // `Plataforma:Puerto` es el ajuste del proxy de desarrollo (T144): con él las URLs del almacén falso pasan por el Worker.
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, ajustes => ajustes["Plataforma:Puerto"] = "5173");
        (_, _super) = await _escenario.IniciarSesionDeSuperadministradorAsync();
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    private async Task<string> RegistrarConLogotipoAsync(byte[] png)
    {
        var registro = await _escenario.PedirAsync(
            HttpMethod.Post, "/plataforma/instituciones", ApoyoDeInstituciones.Plataforma, ApoyoDeInstituciones.NuevaInstitucion("josequinones"), _super);
        Assert.Equal(HttpStatusCode.Created, registro.StatusCode);
        var id = (await EscenarioDeInvitaciones.JsonAsync(registro)).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.OK, (await _escenario.SubirLogotipoAsync(id, png, _super)).StatusCode);

        var identidad = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "josequinones"));
        return identidad.GetProperty("logotipoUrl").GetString()!;
    }

    [Fact]
    public async Task La_portada_recibe_una_URL_del_mismo_origen_que_pasa_por_el_Worker_y_la_imagen_se_sirve()
    {
        var png = ApoyoDeInstituciones.Png(200, 200);

        var url = await RegistrarConLogotipoAsync(png);

        Assert.StartsWith("/api/dev/logotipos/instituciones/", url, StringComparison.Ordinal);
        Assert.DoesNotContain("static.", url, StringComparison.Ordinal);

        // El navegador pide /api/dev/logotipos/{clave} al origen de la institución; el Worker quita el prefijo /api.
        var imagen = await _escenario.PedirAsync(HttpMethod.Get, url["/api".Length..], "josequinones");

        Assert.Equal(HttpStatusCode.OK, imagen.StatusCode);
        Assert.Equal("image/png", imagen.Content.Headers.ContentType?.MediaType);
        Assert.Equal(png, await imagen.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        Assert.Contains("immutable", imagen.Headers.CacheControl?.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/dev/logotipos/no-es-una-clave")]
    [InlineData("/dev/logotipos/instituciones/01a21a49-0679-7828-8f53-ee77685f1242/logotipo/ff67e280bb66391762cb0d8a61e386d1c8d2ef2a48a2f955e3ea2f10948906d8.png")]
    [InlineData("/dev/logotipos/..%2F..%2Fappsettings.json")]
    public async Task Una_clave_inexistente_o_que_no_es_de_logotipo_responde_404(string ruta)
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, ruta, "josequinones");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Fuera_de_desarrollo_el_endpoint_de_logotipos_responde_404(string entorno)
    {
        var controlador = new DesarrolloController(new EntornoDePrueba(entorno), new MesaPartes.Infrastructure.Mensajeria.Falsos.BuzonDeMensajesFalsos(), null);

        Assert.IsType<NotFoundResult>(controlador.ObtenerLogotipo("instituciones/x"));
    }

    private sealed class EntornoDePrueba(string nombre) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = nombre;

        public string ApplicationName { get; set; } = "MesaPartes.Api";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
