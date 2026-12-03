using System.Net;
using System.Reflection;
using MesaPartes.Api.Controladores;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.Middleware;
using MesaPartes.Api.IntegrationTests.Instituciones;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Presentacion;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Pagos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Constancias;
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
/// T262 (FR-221, FR-258, FR-261, SC-203): idempotencia y casos límite del pago con el webhook real, la pasarela simulada y el
/// firmador de pruebas. El mismo mensaje repetido o concurrente tiene un solo efecto; un segundo pago aprobado del mismo
/// expediente y el pago de un expediente archivado quedan para reembolsar sin reabrir nada; la institución desactivada sigue
/// procesando los webhooks de pagos ya iniciados pero no crea pagos nuevos; la firma de otra institución no sirve.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class IdempotenciaDePagosTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Token = "APP_USR-token-de-prueba-9a1b";
    private const string Secreto = "firma-secreta-de-prueba";
    private const string SecretoDeB = "firma-secreta-de-la-institucion-b";
    private const string Ruta = "/pagos/notificaciones/mercadopago";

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
        await GuardarCredencialesAsync(_escenario.InstitucionA, Token, Secreto);
        await GuardarCredencialesAsync(_escenario.InstitucionB, "APP_USR-token-de-la-institucion-b", SecretoDeB);
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task El_mismo_webhook_diez_veces_seguidas_y_en_paralelo_tiene_un_solo_efecto()
    {
        var (expediente, orden) = await IniciarPagoAsync();
        Pasarela.Resolver(orden, "aprobado");
        var mensaje = Firmador.Firmar(orden, Secreto, "req-1");

        // Diez en paralelo y luego diez seguidas, todas con el mismo x-request-id.
        var paralelas = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => NotificarAsync(mensaje)));
        var seguidas = new List<HttpResponseMessage>();
        for (var i = 0; i < 10; i++)
        {
            seguidas.Add(await NotificarAsync(mensaje));
        }

        Assert.All(paralelas.Concat(seguidas), r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(EstadoDePago.Aprobado, await EstadoDelPagoAsync(orden));
        Assert.Equal(EstadoDeExpediente.EnRevision, await EstadoDelExpedienteAsync(expediente));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM movimientos WHERE expediente_id = '{expediente}' AND accion = '{AccionDeMovimiento.PagoAprobado}'"));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM constancias WHERE expediente_id = '{expediente}' AND tipo = '{TipoDeConstancia.Pago}'"));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM mensajes_salientes WHERE plantilla = '{PlantillasDePagos.PagoAprobado}'"));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = '{CatalogoDeAcciones.PagoAprobado}'"));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM eventos_pago WHERE orden_id = '{orden}'"));
    }

    [Fact]
    public async Task Mensajes_distintos_de_la_misma_orden_en_paralelo_tambien_tienen_un_solo_efecto()
    {
        // Mercado Pago puede mandar varios avisos de la misma orden con x-request-id distintos: cambian el pago una sola vez.
        var (expediente, orden) = await IniciarPagoAsync();
        Pasarela.Resolver(orden, "aprobado");

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => NotificarAsync(Firmador.Firmar(orden, Secreto, $"req-{i}"))));

        Assert.All(respuestas, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(EstadoDeExpediente.EnRevision, await EstadoDelExpedienteAsync(expediente));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM movimientos WHERE expediente_id = '{expediente}' AND accion = '{AccionDeMovimiento.PagoAprobado}'"));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM constancias WHERE expediente_id = '{expediente}' AND tipo = '{TipoDeConstancia.Pago}'"));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM mensajes_salientes WHERE plantilla = '{PlantillasDePagos.PagoAprobado}'"));
    }

    [Fact]
    public async Task Un_segundo_pago_aprobado_del_mismo_expediente_queda_para_reembolsar()
    {
        var (expediente, primera) = await IniciarPagoAsync();
        var segunda = await SembrarOtroPagoAsync(expediente);
        Pasarela.Resolver(primera, "aprobado");
        Pasarela.Resolver(segunda, "aprobado");

        Assert.Equal(HttpStatusCode.OK, (await NotificarAsync(Firmador.Firmar(primera, Secreto, "req-1"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await NotificarAsync(Firmador.Firmar(segunda, Secreto, "req-2"))).StatusCode);

        Assert.Equal(EstadoDePago.Aprobado, await EstadoDelPagoAsync(segunda));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM pagos WHERE orden_id = '{segunda}' AND requiere_reembolso"));
        Assert.Equal(0, await ContarAsync($"SELECT count(*) FROM pagos WHERE orden_id = '{primera}' AND requiere_reembolso"));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM movimientos WHERE expediente_id = '{expediente}' AND accion = '{AccionDeMovimiento.PagoAprobado}'"));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM constancias WHERE expediente_id = '{expediente}' AND tipo = '{TipoDeConstancia.Pago}'"));
    }

    [Fact]
    public async Task El_pago_de_un_expediente_archivado_se_registra_sin_reabrirlo()
    {
        var (expediente, orden) = await IniciarPagoAsync();
        // El archivo automático llega en el corte 6; aquí se simula su resultado directamente en la base.
        await _escenario.EjecutarComoPropietarioAsync($"UPDATE expedientes SET estado = '{EstadoDeExpediente.Archivado}' WHERE id = '{expediente}'");
        Pasarela.Resolver(orden, "aprobado");

        var respuesta = await NotificarAsync(Firmador.Firmar(orden, Secreto, "req-1"));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(EstadoDePago.Aprobado, await EstadoDelPagoAsync(orden));
        Assert.Equal(EstadoDeExpediente.Archivado, await EstadoDelExpedienteAsync(expediente));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM pagos WHERE orden_id = '{orden}' AND requiere_reembolso"));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = '{CatalogoDeAcciones.PagoTardioRegistrado}'"));
        Assert.Equal(0, await ContarAsync($"SELECT count(*) FROM constancias WHERE expediente_id = '{expediente}' AND tipo = '{TipoDeConstancia.Pago}'"));
    }

    [Fact]
    public async Task La_institucion_desactivada_procesa_los_webhooks_de_pagos_iniciados_pero_no_crea_pagos_nuevos()
    {
        var (expediente, orden) = await IniciarPagoAsync();
        var otroExpediente = await PresentarAsync();
        await DesactivarInstitucionAAsync();
        Pasarela.Resolver(orden, "aprobado");

        var webhook = await NotificarAsync(Firmador.Firmar(orden, Secreto, "req-1"));
        var nuevo = await _escenario.PedirAsync(HttpMethod.Post, $"/expedientes/{otroExpediente}/pagos", ApoyoDeAcceso.SubdominioA, null, _cookie);

        Assert.Equal(HttpStatusCode.OK, webhook.StatusCode);
        Assert.Equal(EstadoDePago.Aprobado, await EstadoDelPagoAsync(orden));
        Assert.Equal(EstadoDeExpediente.EnRevision, await EstadoDelExpedienteAsync(expediente));
        Assert.Equal(HttpStatusCode.Forbidden, nuevo.StatusCode);
        Assert.Equal("institucion_no_disponible", (await EscenarioDeInvitaciones.JsonAsync(nuevo)).GetProperty("codigo").GetString());
        Assert.Equal(0, await ContarAsync($"SELECT count(*) FROM pagos WHERE expediente_id = '{otroExpediente}'"));
    }

    [Fact]
    public void Solo_el_webhook_de_Mercado_Pago_sigue_disponible_con_la_institucion_desactivada()
    {
        var disponibles = typeof(WebhookMercadoPagoController).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Cast<MemberInfo>().Append(t))
            .Where(m => m.GetCustomAttribute<DisponibleConInstitucionDesactivadaAttribute>() is not null)
            .Select(m => m is Type t ? t.Name : $"{m.DeclaringType!.Name}.{m.Name}")
            .ToList();

        Assert.Equal([$"{nameof(WebhookMercadoPagoController)}.{nameof(WebhookMercadoPagoController.RecibirAsync)}"], disponibles);
    }

    [Fact]
    public async Task Una_firma_hecha_con_el_secreto_de_otra_institucion_es_rechazada()
    {
        var (expediente, orden) = await IniciarPagoAsync();
        Pasarela.Resolver(orden, "aprobado");

        // Firmado con el secreto de B y enviado a A; y firmado con el de A pero enviado a B, que valida con el suyo.
        var conSecretoDeB = await NotificarAsync(Firmador.Firmar(orden, SecretoDeB, "req-1"));
        var enviadoAB = await NotificarAsync(Firmador.Firmar(orden, Secreto, "req-2"), ApoyoDeAcceso.SubdominioB);

        Assert.Equal(HttpStatusCode.Unauthorized, conSecretoDeB.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, enviadoAB.StatusCode);
        Assert.Equal(EstadoDePago.Pendiente, await EstadoDelPagoAsync(orden));
        Assert.Equal(EstadoDeExpediente.PendientePago, await EstadoDelExpedienteAsync(expediente));
        Assert.Equal(0, await ContarAsync("SELECT count(*) FROM eventos_pago"));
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

    private async Task GuardarCredencialesAsync(Guid institucion, string token, string secreto)
    {
        await using var ambito = _escenario.Ambito(institucion);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        db.Add(CredencialesDePago.Crear(institucion, ModoDePago.Prueba, token, secreto, Guid.NewGuid(), _escenario.Reloj.AhoraUtc).Valor);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Desactiva la institución A como lo hace el superadministrador (invalida también la caché del subdominio).</summary>
    private async Task DesactivarInstitucionAAsync()
    {
        var (_, super) = await _escenario.IniciarSesionDeSuperadministradorAsync();
        var respuesta = await _escenario.PedirAsync(
            HttpMethod.Post, $"/plataforma/instituciones/{_escenario.InstitucionA}/desactivar", ApoyoDeInstituciones.Plataforma, null, super);
        Assert.True(respuesta.IsSuccessStatusCode, $"No se pudo desactivar la institución: {(int)respuesta.StatusCode}");
    }

    /// <summary>Presenta un expediente de S/ 15.00 (queda en <c>pendiente_pago</c>) e inicia su pago por la API real.</summary>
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

    /// <summary>Otro pago pendiente del mismo expediente, con su orden por el mismo monto en la pasarela simulada.</summary>
    private async Task<string> SembrarOtroPagoAsync(Guid expedienteId)
    {
        var cancelacion = TestContext.Current.CancellationToken;
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var expediente = await db.Set<Expediente>().SingleAsync(e => e.Id == expedienteId, cancelacion);
        var pago = Pago.Iniciar(expediente, ModoDePago.Simulado, _escenario.Reloj.AhoraUtc).Valor;
        var orden = (await Pasarela.CrearOrdenAsync(Token, new SolicitudDeOrden(
            pago.Referencia, pago.Monto, "Constancia", Guid.NewGuid(), "https://a.ejemplo.pe/pago/retorno"), cancelacion)).OrdenId;
        pago.AsignarOrden(orden);
        db.Add(pago);
        await db.SaveChangesAsync(cancelacion);
        return orden;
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
    private async Task<HttpResponseMessage> NotificarAsync(NotificacionDePago notificacion, string subdominio = ApoyoDeAcceso.SubdominioA)
    {
        using var solicitud = new HttpRequestMessage(HttpMethod.Post, $"{Ruta}?data.id={Uri.EscapeDataString(notificacion.DataId ?? string.Empty)}&type={notificacion.Tipo}")
        {
            Content = System.Net.Http.Json.JsonContent.Create(new { type = notificacion.Tipo, data = new { id = notificacion.DataId } }),
        };
        solicitud.Headers.Add("X-Forwarded-Host", $"{subdominio}.{EscenarioDeInvitaciones.Dominio}");
        solicitud.Headers.Add("X-Origin-Secret", EscenarioDeInvitaciones.Secreto);
        solicitud.Headers.TryAddWithoutValidation("x-signature", notificacion.XSignature);
        solicitud.Headers.Add("x-request-id", notificacion.XRequestId);
        return await _escenario.Cliente.SendAsync(solicitud, TestContext.Current.CancellationToken);
    }
}
