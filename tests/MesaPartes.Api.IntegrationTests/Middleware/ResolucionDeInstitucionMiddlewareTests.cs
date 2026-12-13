using System.Text.Json;
using MesaPartes.Api.Middleware;
using MesaPartes.Application.Instituciones;
using MesaPartes.Application.Puertos;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace MesaPartes.Api.IntegrationTests.Middleware;

/// <summary>Pruebas del middleware de resolución de institución (T032) sin servidor ni base de datos.</summary>
public class ResolucionDeInstitucionMiddlewareTests
{
    private const string Dominio = "mesadepartesvirtual.win";
    private const string Secreto = "secreto-de-prueba-que-no-es-real";

    private static readonly Guid InstitucionActiva = Guid.NewGuid();
    private static readonly Guid InstitucionDesactivada = Guid.NewGuid();

    private sealed class ResolutorFalso : IResolutorDeInstitucion
    {
        public List<string> Consultas { get; } = [];

        public Task<InstitucionResuelta?> ResolverAsync(string subdominio, CancellationToken cancelacion)
        {
            Consultas.Add(subdominio);
            InstitucionResuelta? resultado = subdominio switch
            {
                "unmsm" => new InstitucionResuelta(InstitucionActiva, true),
                "cerrada" => new InstitucionResuelta(InstitucionDesactivada, false),
                _ => null,
            };
            return Task.FromResult(resultado);
        }
    }

    private sealed record Respuesta(
        int Estado, string? Codigo, string? TipoDeContenido, bool SeLlamoAlSiguiente,
        ContextoDeInstitucion Contexto, ResolutorFalso Resolutor);

    private static async Task<Respuesta> EjecutarAsync(
        string? anfitrion, string? secreto = Secreto, string ruta = "/api/institucion/actual")
    {
        var llamado = false;
        var middleware = new ResolucionDeInstitucionMiddleware(
            _ =>
            {
                llamado = true;
                return Task.CompletedTask;
            },
            new AnalizadorDeAnfitrion(Dominio),
            Options.Create(new OpcionesDeResolucion { DominioBase = Dominio, SecretoDeOrigen = Secreto }));

        var http = new DefaultHttpContext();
        http.Request.Path = ruta;
        http.Response.Body = new MemoryStream();
        if (anfitrion is not null)
        {
            http.Request.Headers[ResolucionDeInstitucionMiddleware.EncabezadoDelAnfitrion] = anfitrion;
        }

        if (secreto is not null)
        {
            http.Request.Headers[ResolucionDeInstitucionMiddleware.EncabezadoDelSecreto] = secreto;
        }

        var contexto = new ContextoDeInstitucion();
        var resolutor = new ResolutorFalso();
        await middleware.InvokeAsync(http, contexto, resolutor);

        string? codigo = null;
        http.Response.Body.Position = 0;
        if (http.Response.Body.Length > 0)
        {
            using var json = await JsonDocument.ParseAsync(http.Response.Body, cancellationToken: TestContext.Current.CancellationToken);
            codigo = json.RootElement.GetProperty("codigo").GetString();
        }

        return new Respuesta(http.Response.StatusCode, codigo, http.Response.ContentType, llamado, contexto, resolutor);
    }

    // ---------- Secreto de origen ----------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("secreto-equivocado")]
    [InlineData("secreto-de-prueba-que-no-es-real-y-mas-largo")]
    [InlineData("secreto-de-prueba-que-no-es-rea")]
    public async Task Sin_el_secreto_correcto_se_rechaza_antes_de_mirar_el_anfitrion(string? secreto)
    {
        var respuesta = await EjecutarAsync("unmsm.mesadepartesvirtual.win", secreto);

        Assert.Equal(StatusCodes.Status403Forbidden, respuesta.Estado);
        Assert.Equal("origen_no_autorizado", respuesta.Codigo);
        Assert.False(respuesta.SeLlamoAlSiguiente);
        Assert.False(respuesta.Contexto.EstaFijado);
        Assert.Empty(respuesta.Resolutor.Consultas);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Sin_secreto_configurado_la_canalizacion_no_arranca(string? secretoConfigurado)
    {
        var opciones = Options.Create(new OpcionesDeResolucion { DominioBase = Dominio, SecretoDeOrigen = secretoConfigurado! });

        Assert.Throws<InvalidOperationException>(
            () => new ResolucionDeInstitucionMiddleware(_ => Task.CompletedTask, new AnalizadorDeAnfitrion(Dominio), opciones));
    }

    // ---------- Plataforma e instituciones ----------

    [Fact]
    public async Task El_subdominio_admin_fija_el_contexto_de_plataforma()
    {
        var respuesta = await EjecutarAsync("admin.mesadepartesvirtual.win");

        Assert.True(respuesta.SeLlamoAlSiguiente);
        Assert.True(respuesta.Contexto.EsPlataforma);
        Assert.Empty(respuesta.Resolutor.Consultas);
    }

    [Fact]
    public async Task Una_institucion_activa_fija_su_identificador()
    {
        var respuesta = await EjecutarAsync("UNMSM.mesadepartesvirtual.win:443");

        Assert.True(respuesta.SeLlamoAlSiguiente);
        Assert.False(respuesta.Contexto.EsPlataforma);
        Assert.Equal(InstitucionActiva, respuesta.Contexto.InstitucionId);
        Assert.Equal(["unmsm"], respuesta.Resolutor.Consultas);
    }

    [Fact]
    public async Task Un_subdominio_desconocido_responde_404_institucion_no_encontrada()
    {
        var respuesta = await EjecutarAsync("inexistente.mesadepartesvirtual.win");

        Assert.Equal(StatusCodes.Status404NotFound, respuesta.Estado);
        Assert.Equal("institucion_no_encontrada", respuesta.Codigo);
        Assert.Equal("application/problem+json", respuesta.TipoDeContenido);
        Assert.False(respuesta.SeLlamoAlSiguiente);
        Assert.False(respuesta.Contexto.EstaFijado);
    }

    [Fact]
    public async Task Una_institucion_desactivada_responde_403_institucion_no_disponible_sin_fijar_contexto()
    {
        var respuesta = await EjecutarAsync("cerrada.mesadepartesvirtual.win");

        Assert.Equal(StatusCodes.Status403Forbidden, respuesta.Estado);
        Assert.Equal("institucion_no_disponible", respuesta.Codigo);
        Assert.False(respuesta.SeLlamoAlSiguiente);
        Assert.False(respuesta.Contexto.EstaFijado);
    }

    [Theory]
    [InlineData("www.mesadepartesvirtual.win")]
    [InlineData("api.mesadepartesvirtual.win")]
    [InlineData("static.mesadepartesvirtual.win")]
    [InlineData("ab.mesadepartesvirtual.win")]
    [InlineData("mesadepartesvirtual.win")]
    public async Task Los_nombres_reservados_y_los_que_no_pueden_ser_institucion_responden_404_sin_consultar(string anfitrion)
    {
        var respuesta = await EjecutarAsync(anfitrion);

        Assert.Equal(StatusCodes.Status404NotFound, respuesta.Estado);
        Assert.Equal("institucion_no_encontrada", respuesta.Codigo);
        Assert.Empty(respuesta.Resolutor.Consultas);
    }

    // ---------- Anfitriones ajenos ----------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unmsm.otrodominio.com")]
    [InlineData("evil.com")]
    [InlineData("unmsm.mesadepartesvirtual.win,evil.com")]
    [InlineData("a.b.mesadepartesvirtual.win")]
    public async Task Un_anfitrion_ausente_o_ajeno_responde_400_anfitrion_invalido(string? anfitrion)
    {
        var respuesta = await EjecutarAsync(anfitrion);

        Assert.Equal(StatusCodes.Status400BadRequest, respuesta.Estado);
        Assert.Equal("anfitrion_invalido", respuesta.Codigo);
        Assert.False(respuesta.SeLlamoAlSiguiente);
        Assert.False(respuesta.Contexto.EstaFijado);
        Assert.Empty(respuesta.Resolutor.Consultas);
    }

    // ---------- Sondeos de salud ----------

    [Theory]
    [InlineData("/health")]
    [InlineData("/alive")]
    [InlineData("/HEALTH")]
    public async Task Los_sondeos_de_salud_pasan_sin_secreto_ni_anfitrion_y_sin_fijar_contexto(string ruta)
    {
        var respuesta = await EjecutarAsync(anfitrion: null, secreto: null, ruta: ruta);

        Assert.True(respuesta.SeLlamoAlSiguiente);
        Assert.False(respuesta.Contexto.EstaFijado);
    }

    [Fact]
    public async Task Una_ruta_parecida_a_la_de_salud_no_se_exime()
    {
        var respuesta = await EjecutarAsync(anfitrion: null, secreto: null, ruta: "/health/datos");

        Assert.Equal(StatusCodes.Status403Forbidden, respuesta.Estado);
        Assert.False(respuesta.SeLlamoAlSiguiente);
    }

    // ---------- IP del visitante (T453, enmienda 24, R-01 condición 3) ----------

    private static readonly System.Net.IPAddress IpDelProxy = System.Net.IPAddress.Parse("10.214.0.7");

    /// <returns>El estado y la IP que ve el resto de la canalización (o la de la conexión si no se llamó al siguiente).</returns>
    private static async Task<(int Estado, System.Net.IPAddress? IpVista)> EjecutarConIpAsync(
        string? ipDelVisitante, string? secreto = Secreto, string ruta = "/api/institucion/actual")
    {
        System.Net.IPAddress? vista = null;
        var middleware = new ResolucionDeInstitucionMiddleware(
            siguiente =>
            {
                vista = siguiente.Connection.RemoteIpAddress;
                return Task.CompletedTask;
            },
            new AnalizadorDeAnfitrion(Dominio),
            Options.Create(new OpcionesDeResolucion { DominioBase = Dominio, SecretoDeOrigen = Secreto }));

        var http = new DefaultHttpContext();
        http.Request.Path = ruta;
        http.Response.Body = new MemoryStream();
        http.Connection.RemoteIpAddress = IpDelProxy;
        http.Request.Headers[ResolucionDeInstitucionMiddleware.EncabezadoDelAnfitrion] = "unmsm.mesadepartesvirtual.win";
        if (secreto is not null)
        {
            http.Request.Headers[ResolucionDeInstitucionMiddleware.EncabezadoDelSecreto] = secreto;
        }

        if (ipDelVisitante is not null)
        {
            http.Request.Headers["X-Visitor-IP"] = ipDelVisitante;
        }

        await middleware.InvokeAsync(http, new ContextoDeInstitucion(), new ResolutorFalso());
        return (http.Response.StatusCode, vista ?? http.Connection.RemoteIpAddress);
    }

    [Theory]
    [InlineData("190.12.34.56")]
    [InlineData(" 190.12.34.56 ")]
    [InlineData("2800:200:e840:1234::1")]
    public async Task Con_el_secreto_valido_la_IP_del_visitante_reemplaza_la_del_proxy(string ip)
    {
        var (estado, vista) = await EjecutarConIpAsync(ip);

        Assert.Equal(StatusCodes.Status200OK, estado);
        Assert.Equal(System.Net.IPAddress.Parse(ip.Trim()), vista);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no-es-una-ip")]
    [InlineData("190.12.34.56, 1.2.3.4")]
    [InlineData("190.12.34.56:443")]
    public async Task Sin_una_IP_bien_formada_se_conserva_la_de_la_conexion(string? ip)
    {
        var (estado, vista) = await EjecutarConIpAsync(ip);

        Assert.Equal(StatusCodes.Status200OK, estado);
        Assert.Equal(IpDelProxy, vista);
    }

    [Fact]
    public async Task Sin_el_secreto_la_IP_enviada_no_se_toma()
    {
        var (estado, vista) = await EjecutarConIpAsync("190.12.34.56", secreto: "secreto-equivocado");

        Assert.Equal(StatusCodes.Status403Forbidden, estado);
        Assert.Equal(IpDelProxy, vista);
    }

    [Fact]
    public async Task En_los_sondeos_de_salud_la_IP_enviada_no_se_toma()
    {
        // Las rutas de salud no exigen el secreto, así que tampoco confían en lo que diga el encabezado.
        var (_, vista) = await EjecutarConIpAsync("190.12.34.56", secreto: null, ruta: "/alive");

        Assert.Equal(IpDelProxy, vista);
    }
}
