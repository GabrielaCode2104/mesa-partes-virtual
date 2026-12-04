using System.Net;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Presentacion;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Pagos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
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
/// T261 (FR-219, FR-220, FR-254, SC-202, SC-204): el webhook real <c>recibirNotificacionDeMercadoPago</c> con la pasarela simulada
/// y el firmador de pruebas. Sin sesión y sin <c>X-Requested-With</c>, como lo llama Mercado Pago. La institución sale del
/// <c>Host</c>.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class WebhookTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Token = "APP_USR-token-de-prueba-9a1b";
    private const string Secreto = "firma-secreta-de-prueba";
    private const string Ruta = "/pagos/notificaciones/mercadopago";

    private EscenarioDeInvitaciones _escenario = null!;
    private Guid _tramite;
    private Guid _solicitante;
    private string _cookie = null!;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);
        // Trámite activo de S/ 15.00 con horario de atención: el plazo empieza a correr al aprobarse el pago.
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
    public async Task Una_notificacion_con_firma_valida_aprueba_el_pago_y_pasa_el_expediente_a_revision()
    {
        var (expediente, orden) = await IniciarPagoAsync();
        Pasarela.Resolver(orden, "aprobado");

        var respuesta = await NotificarAsync(Firmador.Firmar(orden, Secreto, "req-1"));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(EstadoDePago.Aprobado, await EstadoDelPagoAsync(orden));
        Assert.Equal(EstadoDeExpediente.EnRevision, await EstadoDelExpedienteAsync(expediente));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = '{CatalogoDeAcciones.PagoAprobado}'"));
    }

    [Fact]
    public async Task El_pago_aprobado_trae_monto_fecha_medio_y_operacion_en_el_estado_y_en_la_constancia_sin_datos_personales()
    {
        // T369 (enmienda 9, FR-283): pantalla 43 y constancia de pago.
        var (expediente, orden) = await IniciarPagoAsync();
        Pasarela.Resolver(orden, "aprobado");
        Assert.Equal(HttpStatusCode.OK, (await NotificarAsync(Firmador.Firmar(orden, Secreto, "req-1"))).StatusCode);

        var estado = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(
            HttpMethod.Get, $"/expedientes/{expediente}/pagos/estado", ApoyoDeAcceso.SubdominioA, null, _cookie));
        var aprobado = estado.GetProperty("pagoAprobado");
        var constanciaId = estado.GetProperty("constanciaPagoId").GetGuid();
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, $"/constancias/{constanciaId}", ApoyoDeAcceso.SubdominioA, null, _cookie);
        var texto = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var pago = System.Text.Json.JsonDocument.Parse(texto).RootElement.GetProperty("pago");

        Assert.Equal("15.00", aprobado.GetProperty("monto").GetString());
        Assert.Equal(_escenario.Reloj.AhoraUtc, aprobado.GetProperty("aprobadoEn").GetDateTimeOffset());
        Assert.Equal(MedioDePago.Tarjeta, aprobado.GetProperty("medio").GetString());
        Assert.StartsWith("SIMPAY", aprobado.GetProperty("numeroOperacion").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(aprobado.GetRawText(), pago.GetRawText());
        Assert.DoesNotContain("70000001", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("solicitante@ejemplo.pe", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("credit_card", texto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task El_estado_trae_el_historial_de_intentos_del_mas_reciente_al_mas_antiguo_con_el_motivo_simple()
    {
        // T370 (enmienda 9, FR-284): un rechazo y un intento nuevo pendiente.
        var (expediente, orden) = await IniciarPagoAsync();
        _escenario.Reloj.Avanzar(TimeSpan.FromMinutes(3));
        var rechazadoEn = _escenario.Reloj.AhoraUtc;
        Pasarela.Resolver(orden, "rechazado");
        Assert.Equal(HttpStatusCode.OK, (await NotificarAsync(Firmador.Firmar(orden, Secreto, "req-1"))).StatusCode);
        _escenario.Reloj.Avanzar(TimeSpan.FromMinutes(2));
        var nuevoEn = _escenario.Reloj.AhoraUtc;
        Assert.Equal(HttpStatusCode.Created, (await _escenario.PedirAsync(
            HttpMethod.Post, $"/expedientes/{expediente}/pagos", ApoyoDeAcceso.SubdominioA, null, _cookie)).StatusCode);

        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, $"/expedientes/{expediente}/pagos/estado", ApoyoDeAcceso.SubdominioA, null, _cookie);
        var texto = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var intentos = System.Text.Json.JsonDocument.Parse(texto).RootElement.GetProperty("intentos").EnumerateArray().ToList();

        Assert.Equal(2, intentos.Count);
        Assert.Equal(EstadoDePago.Pendiente, intentos[0].GetProperty("estado").GetString());
        Assert.Equal(nuevoEn, intentos[0].GetProperty("ocurridoEn").GetDateTimeOffset());
        Assert.False(intentos[0].TryGetProperty("motivoRechazo", out var sinMotivo) && sinMotivo.ValueKind != System.Text.Json.JsonValueKind.Null);
        Assert.Equal(EstadoDePago.Rechazado, intentos[1].GetProperty("estado").GetString());
        Assert.Equal(rechazadoEn, intentos[1].GetProperty("ocurridoEn").GetDateTimeOffset());
        Assert.Equal("El banco emisor rechazó el pago.", intentos[1].GetProperty("motivoRechazo").GetString());
        Assert.DoesNotContain("rejected_by_issuer", texto, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(FirmadorDeWebhooks.FirmaInvalida)]
    [InlineData(FirmadorDeWebhooks.FirmaAntigua)]
    [InlineData("ausente")]
    public async Task Una_firma_invalida_antigua_o_ausente_responde_401_sin_cambios_y_queda_auditada(string firma)
    {
        var (expediente, orden) = await IniciarPagoAsync();
        Pasarela.Resolver(orden, "aprobado");
        var notificacion = firma == "ausente"
            ? new NotificacionDePago(orden, "order", null, "req-1")
            : Firmador.Firmar(orden, Secreto, "req-1", firma);

        var respuesta = await NotificarAsync(notificacion);

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
        Assert.Equal("firma_invalida", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString());
        Assert.Equal(EstadoDePago.Pendiente, await EstadoDelPagoAsync(orden));
        Assert.Equal(EstadoDeExpediente.PendientePago, await EstadoDelExpedienteAsync(expediente));
        Assert.Equal(0, await ContarAsync("SELECT count(*) FROM eventos_pago"));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = '{CatalogoDeAcciones.PagoWebhookRechazado}'"));
    }

    [Fact]
    public async Task Una_orden_con_otro_monto_queda_en_discrepancia_sin_aprobar()
    {
        // Orden creada en la pasarela con un monto distinto del congelado en el expediente (S/ 15.00).
        var expediente = await PresentarAsync();
        var pagoId = Guid.NewGuid();
        var orden = (await Pasarela.CrearOrdenAsync(Token, new SolicitudDeOrden(
            ReferenciaDeExpediente.Desde(pagoId), Dinero.Crear(1.00m).Valor, "Constancia", Guid.NewGuid(), "https://a.ejemplo.pe/pago/retorno"),
            TestContext.Current.CancellationToken)).OrdenId;
        await SembrarPagoAsync(expediente, orden, pagoId);
        Pasarela.Resolver(orden, "aprobado");

        var respuesta = await NotificarAsync(Firmador.Firmar(orden, Secreto, "req-1"));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(EstadoDePago.Pendiente, await EstadoDelPagoAsync(orden));
        Assert.Equal(EstadoDeExpediente.PendientePago, await EstadoDelExpedienteAsync(expediente));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM pagos WHERE orden_id = '{orden}' AND requiere_revision"));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = '{CatalogoDeAcciones.PagoWebhookDiscrepancia}'"));
    }

    [Fact]
    public async Task Si_la_API_de_Mercado_Pago_no_responde_devuelve_503_sin_cambios_ni_evento()
    {
        var (expediente, orden) = await IniciarPagoAsync();
        Pasarela.Resolver(orden, "aprobado");
        Pasarela.Caida = true;
        try
        {
            var respuesta = await NotificarAsync(Firmador.Firmar(orden, Secreto, "req-1"));

            Assert.Equal(HttpStatusCode.ServiceUnavailable, respuesta.StatusCode);
        }
        finally
        {
            Pasarela.Caida = false;
        }

        Assert.Equal(EstadoDePago.Pendiente, await EstadoDelPagoAsync(orden));
        Assert.Equal(EstadoDeExpediente.PendientePago, await EstadoDelExpedienteAsync(expediente));
        Assert.Equal(0, await ContarAsync("SELECT count(*) FROM eventos_pago"));

        // El reintento del proveedor, con el mismo x-request-id, sí se aplica.
        Assert.Equal(HttpStatusCode.OK, (await NotificarAsync(Firmador.Firmar(orden, Secreto, "req-1"))).StatusCode);
        Assert.Equal(EstadoDePago.Aprobado, await EstadoDelPagoAsync(orden));
    }

    [Fact]
    public async Task Un_evento_de_otro_tipo_o_de_una_orden_desconocida_responde_200_sin_cambiar_nada()
    {
        var (expediente, orden) = await IniciarPagoAsync();
        Pasarela.Resolver(orden, "aprobado");

        var otroTipo = Firmador.Firmar(orden, Secreto, "req-1") with { Tipo = "payment" };
        Assert.Equal(HttpStatusCode.OK, (await NotificarAsync(otroTipo)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await NotificarAsync(Firmador.Firmar("ORDEN-QUE-NO-EXISTE", Secreto, "req-2"))).StatusCode);

        Assert.Equal(EstadoDePago.Pendiente, await EstadoDelPagoAsync(orden));
        Assert.Equal(EstadoDeExpediente.PendientePago, await EstadoDelExpedienteAsync(expediente));
    }

    [Fact]
    public async Task La_redireccion_del_navegador_no_cambia_nada_solo_lee_el_estado_guardado()
    {
        var (expediente, orden) = await IniciarPagoAsync();
        // Mercado Pago ya aprobó, pero el webhook aún no llegó: el retorno con parámetros de «aprobado» no confirma nada.
        Pasarela.Resolver(orden, "aprobado");

        var estado = await _escenario.PedirAsync(
            HttpMethod.Get, $"/expedientes/{expediente}/pagos/estado?status=approved&payment_id=123&external_reference=x", ApoyoDeAcceso.SubdominioA, null, _cookie);

        Assert.Equal(HttpStatusCode.OK, estado.StatusCode);
        Assert.Equal(EstadoDePago.Pendiente, (await EscenarioDeInvitaciones.JsonAsync(estado)).GetProperty("estado").GetString());
        Assert.Equal(EstadoDePago.Pendiente, await EstadoDelPagoAsync(orden));
        Assert.Equal(EstadoDeExpediente.PendientePago, await EstadoDelExpedienteAsync(expediente));
    }

    [Fact]
    public async Task El_webhook_no_necesita_sesion_ni_el_encabezado_CSRF_pero_iniciar_el_pago_si()
    {
        var expediente = await PresentarAsync();

        var sinEncabezado = await SiembraDePresentacion.PedirConContenidoAsync(
            _escenario, HttpMethod.Post, $"/expedientes/{expediente}/pagos", ApoyoDeAcceso.SubdominioA, null, null);

        Assert.Equal(HttpStatusCode.Unauthorized, sinEncabezado.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await NotificarAsync(new NotificacionDePago("x", "order", null, "req"))).StatusCode);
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

    /// <summary>Presenta un expediente de S/ 15.00 (queda en <c>pendiente_pago</c>) y lo inicia por la API real.</summary>
    private async Task<(Guid Expediente, string Orden)> IniciarPagoAsync()
    {
        var expediente = await PresentarAsync();
        var respuesta = await _escenario.PedirAsync(HttpMethod.Post, $"/expedientes/{expediente}/pagos", ApoyoDeAcceso.SubdominioA, null, _cookie);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal(ModoDePago.Simulado, cuerpo.GetProperty("modo").GetString());
        var pagoId = cuerpo.GetProperty("pagoId").GetGuid();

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
        Assert.Equal(EstadoDeExpediente.PendientePago, presentado.Expediente.Estado);
        return presentado.Expediente.Id;
    }

    /// <summary>Guarda un pago pendiente del expediente con la orden y el identificador dados (para fijar la referencia).</summary>
    private async Task SembrarPagoAsync(Guid expedienteId, string orden, Guid pagoId)
    {
        var cancelacion = TestContext.Current.CancellationToken;
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var expediente = await db.Set<Expediente>().SingleAsync(e => e.Id == expedienteId, cancelacion);
        var pago = Pago.Iniciar(expediente, ModoDePago.Simulado, _escenario.Reloj.AhoraUtc).Valor;
        db.Entry(pago).Property(p => p.Id).CurrentValue = pagoId;
        db.Entry(pago).Property(p => p.Referencia).CurrentValue = ReferenciaDeExpediente.Desde(pagoId);
        pago.AsignarOrden(orden);
        db.Add(pago);
        await db.SaveChangesAsync(cancelacion);
    }

    private async Task<string> EstadoDelPagoAsync(string orden)
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        return await db.Set<Pago>().Where(p => p.OrdenId == orden).Select(p => p.Estado).SingleAsync(TestContext.Current.CancellationToken);
    }

    private async Task<string> EstadoDelExpedienteAsync(Guid expedienteId)
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        return await db.Set<Expediente>().Where(e => e.Id == expedienteId).Select(e => e.Estado).SingleAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Envía la notificación como Mercado Pago: sin cookie y sin <c>X-Requested-With</c>.</summary>
    private async Task<HttpResponseMessage> NotificarAsync(NotificacionDePago notificacion)
    {
        using var solicitud = new HttpRequestMessage(HttpMethod.Post, $"{Ruta}?data.id={Uri.EscapeDataString(notificacion.DataId ?? string.Empty)}&type={notificacion.Tipo}")
        {
            Content = System.Net.Http.Json.JsonContent.Create(new { type = notificacion.Tipo, data = new { id = notificacion.DataId } }),
        };
        solicitud.Headers.Add("X-Forwarded-Host", $"{ApoyoDeAcceso.SubdominioA}.{EscenarioDeInvitaciones.Dominio}");
        solicitud.Headers.Add("X-Origin-Secret", EscenarioDeInvitaciones.Secreto);
        if (notificacion.XSignature is not null)
        {
            solicitud.Headers.TryAddWithoutValidation("x-signature", notificacion.XSignature);
        }

        if (notificacion.XRequestId is not null)
        {
            solicitud.Headers.Add("x-request-id", notificacion.XRequestId);
        }

        return await _escenario.Cliente.SendAsync(solicitud, TestContext.Current.CancellationToken);
    }
}
