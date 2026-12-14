using System.Net;
using System.Text;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;

namespace MesaPartes.Api.IntegrationTests.Instituciones;

/// <summary>
/// T466 (FR-006 del módulo 1, enmienda 28 del módulo 2, R-230) con la API real y PostgreSQL real: el logotipo rechazado responde
/// <c>422</c> con el código de su causa y las cifras, y la API registra solo la regla, las dimensiones y el tamaño, nunca el
/// contenido ni el nombre del archivo.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class LogotipoRechazadoTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private readonly RegistrosCapturados _registros = new();
    private EscenarioDeInvitaciones _escenario = null!;
    private string _super = null!;
    private Guid _institucion;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, registros: _registros);
        (_, _super) = await _escenario.IniciarSesionDeSuperadministradorAsync();
        var registro = await _escenario.PedirAsync(
            HttpMethod.Post, "/plataforma/instituciones", ApoyoDeInstituciones.Plataforma, ApoyoDeInstituciones.NuevaInstitucion(), _super);
        Assert.Equal(HttpStatusCode.Created, registro.StatusCode);
        _institucion = (await EscenarioDeInvitaciones.JsonAsync(registro)).GetProperty("id").GetGuid();
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Theory]
    [InlineData(1000, 1500)] // vertical de más de 1024 px
    [InlineData(1500, 1000)] // horizontal de más de 1024 px
    [InlineData(3000, 3000)] // cuadrada de más de 1024 px
    public async Task Una_imagen_de_mas_de_1024_px_responde_422_con_su_codigo_y_las_cifras(int ancho, int alto)
    {
        var imagen = ApoyoDeInstituciones.Png(ancho, alto);

        var respuesta = await _escenario.SubirLogotipoAsync(_institucion, imagen, _super);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        var problema = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("logotipo_dimensiones_invalidas", problema.GetProperty("codigo").GetString());
        Assert.Equal(ancho, problema.GetProperty("ancho").GetInt32());
        Assert.Equal(alto, problema.GetProperty("alto").GetInt32());
        Assert.Equal(imagen.Length, problema.GetProperty("tamano").GetInt32());
        Assert.Contains("1024", problema.GetProperty("title").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(800, 400)] // horizontal alargada
    [InlineData(400, 800)] // vertical alargada
    public async Task Una_imagen_alargada_responde_422_logotipo_proporcion_invalida(int ancho, int alto)
    {
        var respuesta = await _escenario.SubirLogotipoAsync(_institucion, ApoyoDeInstituciones.Png(ancho, alto), _super);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("logotipo_proporcion_invalida", Codigo(await EscenarioDeInvitaciones.JsonAsync(respuesta)));
    }

    [Fact]
    public async Task Un_archivo_que_no_es_una_imagen_responde_422_logotipo_formato_invalido()
    {
        var respuesta = await _escenario.SubirLogotipoAsync(_institucion, "<svg/>"u8.ToArray(), _super, "logo.png", "image/png");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("logotipo_formato_invalido", Codigo(await EscenarioDeInvitaciones.JsonAsync(respuesta)));
    }

    [Fact]
    public async Task El_rechazo_registra_solo_la_regla_las_dimensiones_y_el_tamano()
    {
        var imagen = ApoyoDeInstituciones.Png(1000, 1500);
        _registros.Limpiar();

        await _escenario.SubirLogotipoAsync(_institucion, imagen, _super, "mi-logotipo-privado.png");

        var texto = _registros.Texto();
        Assert.Contains("logotipo_dimensiones_invalidas", texto, StringComparison.Ordinal);
        Assert.Contains("1000", texto, StringComparison.Ordinal);
        Assert.Contains("1500", texto, StringComparison.Ordinal);
        Assert.Contains(imagen.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), texto, StringComparison.Ordinal);
        Assert.DoesNotContain("mi-logotipo-privado", texto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task El_rechazo_de_un_archivo_que_no_es_imagen_registra_la_regla_y_el_tamano_sin_el_contenido()
    {
        var contenido = Encoding.UTF8.GetBytes("<svg><!-- CONTENIDO-SECRETO-DEL-ARCHIVO --></svg>");
        _registros.Limpiar();

        await _escenario.SubirLogotipoAsync(_institucion, contenido, _super, "datos-personales.svg");

        var texto = _registros.Texto();
        Assert.Contains("logotipo_formato_invalido", texto, StringComparison.Ordinal);
        Assert.Contains(contenido.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), texto, StringComparison.Ordinal);
        Assert.DoesNotContain("CONTENIDO-SECRETO", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("datos-personales", texto, StringComparison.Ordinal);
    }

    private static string Codigo(JsonElement problema) => problema.GetProperty("codigo").GetString()!;
}
