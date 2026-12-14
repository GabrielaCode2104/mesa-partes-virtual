using System.Net;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Gestion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Presentacion;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Gestion;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Api.IntegrationTests.Expedientes;

/// <summary>
/// T408 (enmienda 20, FR-249, FR-250, FR-294, PA-12): por la API, mesa de partes observa y la observación queda en la casilla de la
/// administrada como notificación, con su constancia de notificación y los avisos por correo y SMS sin el motivo. La administrada
/// la lista en <c>GET /casilla/notificaciones</c> y la abre con <c>POST /casilla/notificaciones/{id}/abrir</c>. El reloj marca el
/// martes 01/12/2026 a las 7:00 de Lima: la notificación surte efecto a las 8:00 y los 2 días hábiles para subsanar vencen el
/// jueves 03/12 a las 17:00.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class NotificacionesDeCasillaTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Motivo = "La solicitud no tiene firma.";
    private static readonly DateTimeOffset SurteEfecto = new(2026, 12, 1, 13, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset SubsanarHasta = new(2026, 12, 3, 22, 0, 0, TimeSpan.Zero);

    private EscenarioDeInvitaciones _escenario = null!;
    private SiembraDeGestion _siembra = null!;
    private Guid _expediente;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, c =>
        {
            EscenarioDeInvitaciones.SubirLimites(c);
            c["Documentos:Almacen"] = "Memoria";
            c["Mensajeria:CanalSms"] = "Encendido"; // enmienda 30: las notificaciones de esta prueba tienen SMS
        });
        _siembra = await SiembraDeGestion.CrearAsync(_escenario, _escenario.InstitucionA, "70");
        _expediente = await _siembra.PresentarAsync();
        await _siembra.ObservarAsync(_expediente, Motivo);
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task Observar_deposita_la_notificacion_con_su_constancia_y_avisa_por_correo_y_sms_sin_el_motivo()
    {
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM notificaciones_casilla WHERE expediente_id = '{_expediente}' AND tipo = 'observacion'"));
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM constancias c JOIN notificaciones_casilla n ON n.id = c.referencia_id WHERE c.tipo = 'notificacion' AND n.expediente_id = '{_expediente}'"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM auditoria WHERE accion = 'notificacion.depositada'"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM auditoria WHERE accion = 'constancia.emitida'"));

        // Los dos avisos quedan en la bandeja de salida, publicados después de guardar; EF descifra destinatario y parámetros.
        var numero = (await SeguimientoAsync()).GetProperty("numero").GetString()!;
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var avisos = await ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>().Set<MensajeSaliente>().AsNoTracking()
            .Where(m => m.Plantilla == PlantillasDeGestion.ExpedienteObservado)
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal([MensajeSaliente.CanalCorreo, MensajeSaliente.CanalSms], avisos.Select(m => m.Canal).Order());
        Assert.Equal(_siembra.Administrada.Correo, Assert.Single(avisos, m => m.Canal == MensajeSaliente.CanalCorreo).DestinatarioEnClaro);
        Assert.All(avisos, m =>
        {
            Assert.NotNull(m.PublicadoEn);
            var parametros = JsonSerializer.Deserialize<Dictionary<string, string>>(m.ParametrosEnClaro!)!;
            Assert.Equal(numero, parametros["numero"]);
            Assert.Equal("01/12/2026 8:00 a. m.", parametros["surte_efecto"]);
            Assert.DoesNotContain("firma", m.ParametrosEnClaro!, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task El_seguimiento_la_gestion_y_la_constancia_traen_cuando_surte_efecto_y_el_plazo_corre_desde_entonces()
    {
        var seguimiento = (await SeguimientoAsync()).GetProperty("observacion");
        var gestion = (await _siembra.ExpedienteDeGestionAsync(_expediente)).GetProperty("observacion");
        var constancias = await _escenario.PedirAsync(HttpMethod.Get, $"/expedientes/{_expediente}/constancias", _siembra.Subdominio, cookie: _siembra.CookieDeAdministrada);

        Assert.Equal(SurteEfecto, seguimiento.GetProperty("surteEfectoEn").GetDateTimeOffset());
        Assert.Equal(SubsanarHasta, seguimiento.GetProperty("subsanarHasta").GetDateTimeOffset());
        Assert.Equal(SurteEfecto, gestion.GetProperty("surteEfectoEn").GetDateTimeOffset());
        var deNotificacion = (await EscenarioDeInvitaciones.JsonAsync(constancias)).GetProperty("constancias").EnumerateArray()
            .Single(c => c.GetProperty("tipo").GetString() == "notificacion");
        Assert.Equal(SurteEfecto, deNotificacion.GetProperty("surteEfectoEn").GetDateTimeOffset());
    }

    [Fact]
    public async Task La_casilla_lista_la_notificacion_sin_leer_con_el_estado_de_los_avisos_leido_de_sus_mensajes()
    {
        // Enmienda 23 (FR-306, T443): el estado de cada aviso se lee de su mensaje de la bandeja de salida; aún no se envió ninguno.
        var cuerpo = await NotificacionesAsync(_siembra.CookieDeAdministrada);

        Assert.Equal(1, cuerpo.GetProperty("sinLeer").GetInt32());
        var notificacion = Assert.Single(cuerpo.GetProperty("notificaciones").EnumerateArray().ToList());
        Assert.Equal("observacion", notificacion.GetProperty("tipo").GetString());
        var numero = notificacion.GetProperty("numeroExpediente").GetString();
        Assert.Equal($"Observación del expediente {numero}", notificacion.GetProperty("titulo").GetString());
        Assert.Equal(_expediente, notificacion.GetProperty("expedienteId").GetGuid());
        Assert.NotEqual(Guid.Empty, notificacion.GetProperty("constanciaId").GetGuid());
        Assert.Equal(SurteEfecto, notificacion.GetProperty("surteEfectoEn").GetDateTimeOffset());
        Assert.False(notificacion.TryGetProperty("primeraLecturaEn", out _));
        Assert.Equal("pendiente", notificacion.GetProperty("avisoCorreo").GetString());
        Assert.Equal("pendiente", notificacion.GetProperty("avisoSms").GetString());
        Assert.False(notificacion.TryGetProperty("resultado", out _));
        Assert.False(notificacion.TryGetProperty("adjunto", out _));
        Assert.Empty((await NotificacionesAsync(_siembra.CookieDeAdministrada, "?tipo=respuesta")).GetProperty("notificaciones").EnumerateArray());
    }

    [Fact]
    public async Task Abrir_registra_la_lectura_una_sola_vez_y_la_casilla_la_cuenta()
    {
        var id = await NotificacionIdAsync();

        var primera = await AbrirAsync(id, _siembra.CookieDeAdministrada);
        _escenario.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        var segunda = await AbrirAsync(id, _siembra.CookieDeAdministrada);

        Assert.Equal(HttpStatusCode.OK, primera.StatusCode);
        Assert.Equal(HttpStatusCode.OK, segunda.StatusCode);
        var leidaEn = (await EscenarioDeInvitaciones.JsonAsync(primera)).GetProperty("primeraLecturaEn").GetDateTimeOffset();
        Assert.Equal(leidaEn, (await EscenarioDeInvitaciones.JsonAsync(segunda)).GetProperty("primeraLecturaEn").GetDateTimeOffset());
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = 'notificacion.leida' AND entidad_id = '{id}'"));
        Assert.Equal(0, (await NotificacionesAsync(_siembra.CookieDeAdministrada)).GetProperty("sinLeer").GetInt32());

        var casilla = await _escenario.PedirAsync(HttpMethod.Get, "/casilla", _siembra.Subdominio, cookie: _siembra.CookieDeAdministrada);
        Assert.Equal(1, (await EscenarioDeInvitaciones.JsonAsync(casilla)).GetProperty("contadores").GetProperty("notificaciones").GetInt32());
    }

    [Fact]
    public async Task Otro_administrado_no_ve_la_notificacion_y_abrirla_es_404()
    {
        var (_, cookieDeOtro) = await SiembraDePresentacion.AdministradoConCasillaAsync(_escenario, _escenario.InstitucionA, "70654321", "otro70@ejemplo.pe");
        var id = await NotificacionIdAsync();

        var abrir = await AbrirAsync(id, cookieDeOtro);

        Assert.Equal(HttpStatusCode.NotFound, abrir.StatusCode);
        Assert.Empty((await NotificacionesAsync(cookieDeOtro)).GetProperty("notificaciones").EnumerateArray());
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM notificaciones_casilla WHERE id = '{id}' AND primera_lectura_en IS NULL"));
    }

    // ---------- ayudantes ----------

    private async Task<JsonElement> SeguimientoAsync()
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, $"/expedientes/{_expediente}", _siembra.Subdominio, cookie: _siembra.CookieDeAdministrada);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return await EscenarioDeInvitaciones.JsonAsync(respuesta);
    }

    private async Task<JsonElement> NotificacionesAsync(string cookie, string consulta = "")
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, $"/casilla/notificaciones{consulta}", _siembra.Subdominio, cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return await EscenarioDeInvitaciones.JsonAsync(respuesta);
    }

    private async Task<Guid> NotificacionIdAsync()
        => (await NotificacionesAsync(_siembra.CookieDeAdministrada)).GetProperty("notificaciones")[0].GetProperty("id").GetGuid();

    private Task<HttpResponseMessage> AbrirAsync(Guid id, string cookie)
        => _escenario.PedirAsync(HttpMethod.Post, $"/casilla/notificaciones/{id}/abrir", _siembra.Subdominio, cookie: cookie);
}
