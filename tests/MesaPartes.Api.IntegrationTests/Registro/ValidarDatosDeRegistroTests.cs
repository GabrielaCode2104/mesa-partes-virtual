using System.Net;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Mensajeria;
using static MesaPartes.Api.IntegrationTests.Registro.ApoyoDeRegistro;

namespace MesaPartes.Api.IntegrationTests.Registro;

/// <summary>
/// T150 (FR-049, FR-010, FR-038; P070) con la API real y PostgreSQL real: el primer paso del registro comprueba el DNI y el correo
/// antes de pedir aceptaciones y contraseña. Un DNI o un correo ya usados responden 409 sin datos del titular; el titular del DNI
/// recibe un aviso por correo (una vez por hora) y el intento queda en la auditoría sin el DNI ni el correo.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class ValidarDatosDeRegistroTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Ruta = "/registro/validar-datos";

    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync() => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    private static object Cuerpo(Datos datos) => datos.Celular is null
        ? new { dni = datos.Dni, nombres = datos.Nombres, correo = datos.Correo }
        : new { dni = datos.Dni, nombres = datos.Nombres, correo = datos.Correo, celular = datos.Celular };

    private Task<HttpResponseMessage> ValidarAsync(Datos datos, string subdominio = Subdominio)
        => _escenario.PedirAsync(HttpMethod.Post, Ruta, subdominio, Cuerpo(datos));

    private async Task RegistrarTitularAsync()
    {
        var registro = await RegistroIdAsync(await _escenario.IniciarAsync(new Datos()));
        Assert.Equal(HttpStatusCode.Created, (await _escenario.VerificarAsync(registro, await _escenario.CodigoAsync())).StatusCode);
    }

    private async Task<int> AvisosAlTitularAsync()
    {
        await _escenario.EnviarMensajesPendientesAsync();
        return _escenario.Buzon.Mensajes.Count(m => m.Canal == CanalDeMensaje.Correo && m.Destinatario == "maria.quispe@gmail.com"
            && m.Asunto is not null && m.Asunto.Contains("intentó", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Con_datos_libres_responde_204_y_no_crea_nada()
    {
        var usuarios = await _escenario.ContarAsync("SELECT count(*) FROM usuarios");
        var mensajes = _escenario.Buzon.Mensajes.Count;

        var respuesta = await ValidarAsync(new Datos());

        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM registros_pendientes"));
        Assert.Equal(usuarios, await _escenario.ContarAsync("SELECT count(*) FROM usuarios"));
        await _escenario.EnviarMensajesPendientesAsync();
        Assert.Equal(mensajes, _escenario.Buzon.Mensajes.Count);
    }

    [Fact]
    public async Task Un_DNI_ya_registrado_responde_409_sin_datos_del_titular()
    {
        await RegistrarTitularAsync();

        var respuesta = await ValidarAsync(new Datos(Correo: "otra.persona@gmail.com", Celular: "912345678"));

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        var texto = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("dni_ya_registrado", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("maria.quispe", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("María", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("987654321", texto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Un_correo_ya_usado_por_otra_cuenta_responde_409_correo_no_disponible()
    {
        await RegistrarTitularAsync();

        var respuesta = await ValidarAsync(new Datos(Dni: "70123456", Celular: "912345678"));

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        var texto = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("correo_no_disponible", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("45879123", texto, StringComparison.Ordinal);
        Assert.Equal(0, await AvisosAlTitularAsync());
    }

    [Fact]
    public async Task El_titular_recibe_un_aviso_por_correo_una_sola_vez_por_hora()
    {
        await RegistrarTitularAsync();
        var antes = await AvisosAlTitularAsync();

        await ValidarAsync(new Datos(Correo: "otra.persona@gmail.com", Celular: "912345678"));
        await ValidarAsync(new Datos(Correo: "otra.persona@gmail.com", Celular: "912345678"));

        Assert.Equal(antes + 1, await AvisosAlTitularAsync());
    }

    [Fact]
    public async Task El_intento_queda_en_la_auditoria_cada_vez_y_sin_el_DNI_ni_el_correo()
    {
        await RegistrarTitularAsync();

        await ValidarAsync(new Datos(Correo: "otra.persona@gmail.com", Celular: "912345678"));
        await ValidarAsync(new Datos(Correo: "otra.persona@gmail.com", Celular: "912345678"));
        await ValidarAsync(new Datos(Dni: "70123456", Celular: "912345678"));

        Assert.Equal(2, await _escenario.ContarAsync("SELECT count(*) FROM auditoria WHERE accion = 'usuario.registro_rechazado_por_dni'"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM auditoria WHERE accion = 'usuario.registro_rechazado_por_correo'"));
        Assert.Equal(0, await _escenario.ContarAsync(
            "SELECT count(*) FROM auditoria WHERE accion LIKE 'usuario.registro_rechazado%' AND (coalesce(motivo, '') LIKE '%45879123%' OR coalesce(motivo, '') LIKE '%@%')"));
    }

    [Theory]
    [InlineData("1234567", "María Quispe", "maria@gmail.com", "987654321")]
    [InlineData("45879123", "Ma", "maria@gmail.com", "987654321")]
    [InlineData("45879123", "María Quispe", "no-es-un-correo", "987654321")]
    [InlineData("45879123", "María Quispe", "maria@gmail.com", "187654321")]
    [InlineData("45879123", "María Quispe", "maria@gmail.com", "9876543210")]
    public async Task Con_datos_de_formato_invalido_responde_422_validacion(string dni, string nombres, string correo, string celular)
    {
        var respuesta = await ValidarAsync(new Datos(dni, nombres, correo, celular));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("validacion", await CodigoDelProblemaAsync(respuesta));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Sin_celular_de_contacto_los_datos_son_validos(string? celular)
    {
        // T471 (enmienda 30): el celular de contacto es opcional; solo se valida su formato si se escribe.
        var respuesta = await ValidarAsync(new Datos(Celular: celular));

        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
    }

    [Fact]
    public async Task El_mismo_DNI_en_otra_institucion_no_se_rechaza()
    {
        await RegistrarTitularAsync();

        var respuesta = await ValidarAsync(new Datos(), OtroSubdominio);

        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
    }

    [Fact]
    public async Task Iniciar_el_registro_repite_la_comprobacion_si_el_DNI_se_registro_entre_los_pasos()
    {
        Assert.Equal(HttpStatusCode.NoContent, (await ValidarAsync(new Datos())).StatusCode);
        await RegistrarTitularAsync();

        var respuesta = await _escenario.IniciarAsync(new Datos(Correo: "otra.persona@gmail.com", Celular: "912345678"));

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("dni_ya_registrado", await CodigoDelProblemaAsync(respuesta));
    }

    [Fact]
    public async Task Tiene_limite_de_solicitudes_como_el_registro()
    {
        HttpStatusCode? ultimo = null;
        for (var i = 0; i < 40; i++)
        {
            ultimo = (await ValidarAsync(new Datos())).StatusCode;
            if (ultimo == HttpStatusCode.TooManyRequests)
            {
                break;
            }
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, ultimo);
    }
}
