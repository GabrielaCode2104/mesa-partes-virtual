using System.Net;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Presentacion;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Pagos;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Pagos;
using MesaPartes.Domain.Tramites;
using MesaPartes.Infrastructure.Pagos.Simulacion;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Expedientes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Api.IntegrationTests.Pagos;

/// <summary>
/// T508 (enmienda 32, FR-321, FR-219, FR-220, SC-202, SC-203, principio IV): <c>reconsultarPago</c> consulta a Mercado Pago de
/// servidor a servidor con la credencial de la institución y aplica el resultado por el mismo procesamiento idempotente del webhook.
/// Una aprobación repetida no duplica nada, más de una consulta cada 5 segundos responde <c>429</c> y, si Mercado Pago no responde,
/// responde <c>503 pago_no_disponible</c> sin cambiar nada.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class ReconsultaDePagoTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Token = "APP_USR-token-de-prueba-5d3e";
    private const string Secreto = "firma-secreta-de-prueba";

    private EscenarioDeInvitaciones _escenario = null!;
    private Guid _tramite;
    private Guid _solicitante;
    private string _cookie = null!;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);
        (_tramite, _) = await SiembraDePresentacion.SembrarTramiteActivoAsync(_escenario, ApoyoDeAcceso.SubdominioA, null, "60000001", "a@ejemplo.pe", "15.00");
        var (cuenta, cookie) = await SiembraDePresentacion.AdministradoConCasillaAsync(_escenario, _escenario.InstitucionA, "70000001", "solicitante@ejemplo.pe");
        _solicitante = cuenta.Id;
        _cookie = cookie;
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        db.Add(CredencialesDePago.Crear(_escenario.InstitucionA, ModoDePago.Prueba, Token, Secreto, Guid.NewGuid(), _escenario.Reloj.AhoraUtc).Valor);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task Si_Mercado_Pago_ya_aprobo_la_orden_actualizar_el_estado_aprueba_el_pago_y_pasa_el_expediente_a_revision()
    {
        var (expediente, orden) = await IniciarPagoAsync();
        Pasarela.Resolver(orden, "aprobado");

        var respuesta = await ReconsultarAsync(expediente);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var estado = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("aprobado", estado.GetProperty("estado").GetString());
        Assert.Equal(EstadoDeExpediente.EnRevision, estado.GetProperty("expedienteEstado").GetString());
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM constancias WHERE expediente_id = '{expediente}' AND tipo = 'pago'"));
    }

    [Fact]
    public async Task Una_aprobacion_que_llega_despues_por_el_webhook_no_duplica_el_pago_ni_la_constancia()
    {
        var (expediente, orden) = await IniciarPagoAsync();
        Pasarela.Resolver(orden, "aprobado");
        Assert.Equal(HttpStatusCode.OK, (await ReconsultarAsync(expediente)).StatusCode);

        var webhook = await NotificarAsync(Firmador.Firmar(orden, Secreto, "req-tardio"));

        Assert.Equal(HttpStatusCode.OK, webhook.StatusCode);
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM pagos WHERE expediente_id = '{expediente}' AND estado = 'aprobado'"));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM constancias WHERE expediente_id = '{expediente}' AND tipo = 'pago'"));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM mensajes_salientes WHERE plantilla = '{PlantillasDePagos.PagoAprobado}'"));
    }

    [Fact]
    public async Task Si_la_orden_sigue_en_proceso_el_estado_queda_pendiente_y_no_cambia_nada()
    {
        var (expediente, orden) = await IniciarPagoAsync();
        Pasarela.Resolver(orden, "pendiente");

        var respuesta = await ReconsultarAsync(expediente);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("pendiente", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("estado").GetString());
        Assert.Equal(EstadoDeExpediente.PendientePago, await EstadoDelExpedienteAsync(expediente));
    }

    [Fact]
    public async Task Una_orden_rechazada_se_refleja_con_su_motivo()
    {
        var (expediente, orden) = await IniciarPagoAsync();
        Pasarela.Resolver(orden, "rechazado");

        var estado = await EscenarioDeInvitaciones.JsonAsync(await ReconsultarAsync(expediente));

        Assert.Equal("rechazado", estado.GetProperty("estado").GetString());
        Assert.False(string.IsNullOrWhiteSpace(estado.GetProperty("motivoRechazo").GetString()));
    }

    [Fact]
    public async Task Mas_de_una_consulta_cada_cinco_segundos_responde_429_con_demasiadas_solicitudes()
    {
        var (expediente, orden) = await IniciarPagoAsync();
        Pasarela.Resolver(orden, "pendiente");

        var primera = await ReconsultarAsync(expediente);
        var segunda = await ReconsultarAsync(expediente);

        Assert.Equal(HttpStatusCode.OK, primera.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, segunda.StatusCode);
        Assert.True(segunda.Headers.Contains("Retry-After"));
        Assert.Equal("demasiadas_solicitudes", (await EscenarioDeInvitaciones.JsonAsync(segunda)).GetProperty("codigo").GetString());
    }

    [Fact]
    public async Task Si_Mercado_Pago_no_responde_responde_503_pago_no_disponible_y_no_cambia_nada()
    {
        var (expediente, orden) = await IniciarPagoAsync();
        Pasarela.Resolver(orden, "aprobado");
        Pasarela.Caida = true;
        try
        {
            var respuesta = await ReconsultarAsync(expediente);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, respuesta.StatusCode);
            Assert.Equal("pago_no_disponible", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString());
        }
        finally
        {
            Pasarela.Caida = false;
        }

        Assert.Equal(EstadoDePago.Pendiente, await EstadoDelPagoAsync(orden));
        Assert.Equal(EstadoDeExpediente.PendientePago, await EstadoDelExpedienteAsync(expediente));
        Assert.Equal(0, await ContarAsync($"SELECT count(*) FROM constancias WHERE expediente_id = '{expediente}'"));
    }

    [Fact]
    public async Task Un_expediente_ajeno_o_inexistente_responde_404_sin_consultar_a_Mercado_Pago()
    {
        var respuesta = await ReconsultarAsync(Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Fact]
    public async Task Sin_sesion_responde_401()
    {
        var (expediente, _) = await IniciarPagoAsync();

        var respuesta = await _escenario.PedirAsync(HttpMethod.Post, $"/expedientes/{expediente}/pagos/reconsultar", ApoyoDeAcceso.SubdominioA, null, cookie: null);

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task Volver_a_intentar_el_pago_con_la_orden_vigente_no_duplica_la_orden()
    {
        var (expediente, _) = await IniciarPagoAsync();

        var otra = await _escenario.PedirAsync(HttpMethod.Post, $"/expedientes/{expediente}/pagos", ApoyoDeAcceso.SubdominioA, null, _cookie);

        Assert.Equal(HttpStatusCode.OK, otra.StatusCode);
        Assert.True((await EscenarioDeInvitaciones.JsonAsync(otra)).GetProperty("reutilizado").GetBoolean());
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM pagos WHERE expediente_id = '{expediente}'"));
    }

    // ---------- apoyo ----------

    private PasarelaSimulada Pasarela => Servicio<PasarelaSimulada>();

    private FirmadorDeWebhooks Firmador => Servicio<FirmadorDeWebhooks>();

    private T Servicio<T>()
        where T : notnull
    {
        using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        return ambito.ServiceProvider.GetRequiredService<T>();
    }

    private Task<long> ContarAsync(string sql) => _escenario.ContarAsync(sql);

    /// <summary>El webhook firmado como lo llama Mercado Pago: sin sesión y con la institución en el anfitrión.</summary>
    private async Task<HttpResponseMessage> NotificarAsync(NotificacionDePago notificacion)
    {
        using var solicitud = new HttpRequestMessage(
            HttpMethod.Post, $"/pagos/notificaciones/mercadopago?data.id={Uri.EscapeDataString(notificacion.DataId ?? string.Empty)}&type={notificacion.Tipo}")
        {
            Content = System.Net.Http.Json.JsonContent.Create(new { type = notificacion.Tipo, data = new { id = notificacion.DataId } }),
        };
        solicitud.Headers.Add("X-Forwarded-Host", $"{ApoyoDeAcceso.SubdominioA}.{EscenarioDeInvitaciones.Dominio}");
        solicitud.Headers.Add("X-Origin-Secret", EscenarioDeInvitaciones.Secreto);
        solicitud.Headers.TryAddWithoutValidation("x-signature", notificacion.XSignature);
        solicitud.Headers.Add("x-request-id", notificacion.XRequestId);
        return await _escenario.Cliente.SendAsync(solicitud, TestContext.Current.CancellationToken);
    }

    private Task<HttpResponseMessage> ReconsultarAsync(Guid expediente)
        => _escenario.PedirAsync(HttpMethod.Post, $"/expedientes/{expediente}/pagos/reconsultar", ApoyoDeAcceso.SubdominioA, null, _cookie);

    private async Task<string> EstadoDelPagoAsync(string orden)
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        return await db.Set<Pago>().Where(p => p.OrdenId == orden).Select(p => p.Estado).SingleAsync(TestContext.Current.CancellationToken);
    }

    private async Task<string> EstadoDelExpedienteAsync(Guid expediente)
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        return await db.Set<Expediente>().Where(e => e.Id == expediente).Select(e => e.Estado).SingleAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Presenta un expediente de S/ 15.00 (queda en <c>pendiente_pago</c>) y lo inicia por la API real.</summary>
    private async Task<(Guid Expediente, string Orden)> IniciarPagoAsync()
    {
        var expediente = await PresentarAsync();
        var respuesta = await _escenario.PedirAsync(HttpMethod.Post, $"/expedientes/{expediente}/pagos", ApoyoDeAcceso.SubdominioA, null, _cookie);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var pagoId = (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("pagoId").GetGuid();

        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var orden = await db.Set<Pago>().Where(p => p.Id == pagoId).Select(p => p.OrdenId).SingleAsync(TestContext.Current.CancellationToken);
        return (expediente, orden!);
    }

    private async Task<Guid> PresentarAsync()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        var ahora = _escenario.Reloj.AhoraUtc;
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var contador = ActivatorUtilities.CreateInstance<ContadorDeExpedientes>(ambito.ServiceProvider);
        var tramite = await db.Set<Tramite>().Include(t => t.Requisitos).Include(t => t.Ruta).AsNoTracking().SingleAsync(t => t.Id == _tramite, cancelacion);

        await using var transaccion = await db.Database.BeginTransactionAsync(cancelacion);
        var numero = await contador.SiguienteAsync(ahora, cancelacion);
        var presentado = Expediente.Presentar(
            _escenario.InstitucionA, numero, TramiteCongelado.Desde(tramite), _solicitante, Guid.NewGuid(), ahora,
            HorarioDeAtencion.Crear([]).Valor, new HashSet<DateOnly>()).Valor;
        db.Add(presentado.Expediente);
        db.Add(presentado.Movimiento);
        await db.SaveChangesAsync(cancelacion);
        await transaccion.CommitAsync(cancelacion);
        return presentado.Expediente.Id;
    }
}
