using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Gestion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Presentacion;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Seguridad;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Notificaciones;

/// <summary>
/// T443 (enmienda 23; FR-244, FR-248, FR-251, FR-305, FR-306, PA-12): la respuesta notificada en la casilla de la administrada. La
/// lista y la abre con la decisión, el motivo solo si se denegó, el documento firmado, la constancia, el plazo de cinco días hábiles
/// para confirmar y el estado de los avisos; la lectura es idempotente; otro administrado recibe <c>404</c>; el documento de la
/// respuesta solo se descarga después de notificado, y la constancia de notificación no lleva datos personales. El reloj marca el
/// martes 01/12/2026 poco después de las 7:00 de Lima: surte efecto a las 8:00 y quedan cinco días hábiles para confirmar.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class RespuestaEnCasillaTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Motivo = "Las notas de 5.º de primaria no están regularizadas.";
    private static readonly byte[] Certificado = PdfDePrueba.Certificado;
    private static readonly DateTimeOffset Apertura = new(2026, 12, 1, 13, 0, 0, TimeSpan.Zero);

    private EscenarioDeInvitaciones _escenario = null!;
    private SiembraDeGestion _siembra = null!;
    private string _cookieDeDirector = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, c =>
        {
            EscenarioDeInvitaciones.SubirLimites(c);
            c["Documentos:Almacen"] = "Memoria";
            c["Mensajeria:CanalSms"] = "Encendido"; // enmienda 30: las notificaciones de esta prueba tienen SMS
        });
        _siembra = await SiembraDeGestion.CrearAsync(_escenario, _escenario.InstitucionA, "70");
        var director = await _escenario.CrearCuentaAsync("70000004", "director70@ejemplo.pe", conSegundoFactor: true,
            rolDePersonal: Roles.Director, institucion: _escenario.InstitucionA);
        _cookieDeDirector = await _escenario.SesionActivaAsync(director);
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task La_casilla_lista_la_respuesta_aprobada_con_el_documento_la_constancia_el_plazo_y_los_avisos()
    {
        var expediente = await NotificadoAsync();

        var cuerpo = await NotificacionesAsync(_siembra.CookieDeAdministrada, "?tipo=respuesta");

        Assert.Equal(1, cuerpo.GetProperty("sinLeer").GetInt32());
        var respuesta = Assert.Single(cuerpo.GetProperty("notificaciones").EnumerateArray().ToList());
        var numero = respuesta.GetProperty("numeroExpediente").GetString();
        Assert.Equal("respuesta", respuesta.GetProperty("tipo").GetString());
        Assert.Equal($"Respuesta del expediente {numero}", respuesta.GetProperty("titulo").GetString());
        Assert.Equal(expediente, respuesta.GetProperty("expedienteId").GetGuid());
        Assert.False(string.IsNullOrWhiteSpace(respuesta.GetProperty("tramiteNombre").GetString())); // T497 (FR-317)
        Assert.Equal("respuesta.pdf", respuesta.GetProperty("documentoNombre").GetString());
        Assert.Equal("aprobado", respuesta.GetProperty("resultado").GetString());
        Assert.False(respuesta.TryGetProperty("motivoDenegacion", out _));
        var adjunto = respuesta.GetProperty("adjunto");
        Assert.Equal(await RespuestaIdAsync(expediente), adjunto.GetProperty("id").GetGuid());
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Certificado)), adjunto.GetProperty("sha256").GetString());
        Assert.NotEqual(Guid.Empty, respuesta.GetProperty("constanciaId").GetGuid());
        Assert.Equal(Apertura, respuesta.GetProperty("surteEfectoEn").GetDateTimeOffset());
        Assert.False(respuesta.TryGetProperty("primeraLecturaEn", out _));
        Assert.Equal(22, respuesta.GetProperty("plazoConfirmacionHasta").GetDateTimeOffset().UtcDateTime.Hour);
        Assert.Equal(5, respuesta.GetProperty("diasHabilesRestantes").GetInt32());
        Assert.Equal("pendiente", respuesta.GetProperty("avisoCorreo").GetString());
        Assert.Equal("pendiente", respuesta.GetProperty("avisoSms").GetString());

        var gestion = (await _siembra.ExpedienteDeGestionAsync(expediente)).GetProperty("notificacion");
        Assert.Equal(gestion.GetProperty("plazoConfirmacionHasta").GetDateTimeOffset(), respuesta.GetProperty("plazoConfirmacionHasta").GetDateTimeOffset());
        Assert.Equal(gestion.GetProperty("constanciaId").GetGuid(), respuesta.GetProperty("constanciaId").GetGuid());
    }

    [Fact]
    public async Task La_respuesta_denegada_trae_el_motivo()
    {
        await NotificadoAsync("denegado", Motivo);

        var respuesta = (await NotificacionesAsync(_siembra.CookieDeAdministrada, "?tipo=respuesta")).GetProperty("notificaciones")[0];

        Assert.Equal("denegado", respuesta.GetProperty("resultado").GetString());
        Assert.Equal(Motivo, respuesta.GetProperty("motivoDenegacion").GetString());
        Assert.DoesNotContain("deneg", respuesta.GetProperty("titulo").GetString()!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Abrir_la_respuesta_registra_la_lectura_una_sola_vez_y_no_cambia_el_plazo()
    {
        var expediente = await NotificadoAsync();
        var id = await NotificacionIdAsync();

        var primera = await AbrirAsync(id, _siembra.CookieDeAdministrada);
        _escenario.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        var segunda = await AbrirAsync(id, _siembra.CookieDeAdministrada);

        Assert.Equal(HttpStatusCode.OK, primera.StatusCode);
        Assert.Equal(HttpStatusCode.OK, segunda.StatusCode);
        var abierta = await EscenarioDeInvitaciones.JsonAsync(primera);
        var otraVez = await EscenarioDeInvitaciones.JsonAsync(segunda);
        Assert.Equal("aprobado", abierta.GetProperty("resultado").GetString());
        Assert.Equal(abierta.GetProperty("primeraLecturaEn").GetDateTimeOffset(), otraVez.GetProperty("primeraLecturaEn").GetDateTimeOffset());
        Assert.Equal(abierta.GetProperty("plazoConfirmacionHasta").GetDateTimeOffset(), otraVez.GetProperty("plazoConfirmacionHasta").GetDateTimeOffset());
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = 'notificacion.leida' AND entidad_id = '{id}'"));
        Assert.Equal(0, (await NotificacionesAsync(_siembra.CookieDeAdministrada)).GetProperty("sinLeer").GetInt32());
        Assert.Equal(
            abierta.GetProperty("primeraLecturaEn").GetDateTimeOffset(),
            (await _siembra.ExpedienteDeGestionAsync(expediente)).GetProperty("notificacion").GetProperty("primeraLecturaEn").GetDateTimeOffset());
    }

    [Fact]
    public async Task Otro_administrado_no_ve_la_respuesta_y_abrirla_es_404()
    {
        await NotificadoAsync();
        var (_, cookieDeOtro) = await SiembraDePresentacion.AdministradoConCasillaAsync(_escenario, _escenario.InstitucionA, "70654321", "otro70@ejemplo.pe");
        var id = await NotificacionIdAsync();

        var abrir = await AbrirAsync(id, cookieDeOtro);

        Assert.Equal(HttpStatusCode.NotFound, abrir.StatusCode);
        Assert.Empty((await NotificacionesAsync(cookieDeOtro)).GetProperty("notificaciones").EnumerateArray());
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM notificaciones_casilla WHERE id = '{id}' AND primera_lectura_en IS NULL"));
    }

    [Fact]
    public async Task El_documento_de_la_respuesta_solo_se_descarga_despues_de_notificado()
    {
        var expediente = await _siembra.PresentarAsync();
        var version = await _siembra.ResueltoAsync(expediente, _cookieDeDirector, Certificado);
        var documento = await RespuestaIdAsync(expediente);

        var antes = await DescargarAsync(expediente, documento);
        Assert.Equal(HttpStatusCode.NotFound, antes.StatusCode);

        var notificado = await _siembra.AccionAsync(expediente, "notificar", new { versionEsperada = version });
        Assert.Equal(HttpStatusCode.OK, notificado.StatusCode);
        var despues = await DescargarAsync(expediente, documento);

        Assert.Equal(HttpStatusCode.OK, despues.StatusCode);

        // T497 y T516: el titular recibe el entregable, no el original, con el sello estampado en la última página; como el
        // certificado tiene poco texto y el sello cabe, el entregable tiene las mismas páginas que el original (una).
        var contenido = await despues.Content.ReadAsByteArrayAsync(Ct);
        Assert.NotEqual(Certificado, contenido);
        using var flujo = new MemoryStream(contenido);
        using var entregable = PdfSharp.Pdf.IO.PdfReader.Open(flujo, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Assert.Equal(1, entregable.PageCount);
    }

    [Fact]
    public async Task La_constancia_de_notificacion_de_la_respuesta_no_lleva_datos_personales_ni_la_decision()
    {
        await NotificadoAsync("denegado", Motivo);
        var constanciaId = (await NotificacionesAsync(_siembra.CookieDeAdministrada, "?tipo=respuesta"))
            .GetProperty("notificaciones")[0].GetProperty("constanciaId").GetGuid();

        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, $"/constancias/{constanciaId}", _siembra.Subdominio, cookie: _siembra.CookieDeAdministrada);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var texto = await respuesta.Content.ReadAsStringAsync(Ct);
        var constancia = JsonDocument.Parse(texto).RootElement;
        Assert.Equal("notificacion", constancia.GetProperty("tipo").GetString());
        Assert.Equal("Colegio Los Andes", constancia.GetProperty("institucion").GetString());
        Assert.Equal(Apertura, constancia.GetProperty("surteEfectoEn").GetDateTimeOffset());
        foreach (var prohibido in new[] { "Rosa", "Quispe", "70123456", "rosa70@ejemplo.pe", "987654321", "regularizadas", "deneg" })
        {
            Assert.DoesNotContain(prohibido, texto, StringComparison.OrdinalIgnoreCase);
        }
    }

    // ---------- ayudantes ----------

    private async Task<Guid> NotificadoAsync(string resultado = "aprobado", string? motivo = null)
    {
        var expediente = await _siembra.PresentarAsync();
        var version = await _siembra.ResueltoAsync(expediente, _cookieDeDirector, Certificado, resultado, motivo);
        var notificado = await _siembra.AccionAsync(expediente, "notificar", new { versionEsperada = version });
        Assert.Equal(HttpStatusCode.OK, notificado.StatusCode);
        return expediente;
    }

    private async Task<JsonElement> NotificacionesAsync(string cookie, string consulta = "")
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, $"/casilla/notificaciones{consulta}", _siembra.Subdominio, cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return await EscenarioDeInvitaciones.JsonAsync(respuesta);
    }

    private async Task<Guid> NotificacionIdAsync()
        => (await NotificacionesAsync(_siembra.CookieDeAdministrada, "?tipo=respuesta")).GetProperty("notificaciones")[0].GetProperty("id").GetGuid();

    private Task<HttpResponseMessage> AbrirAsync(Guid id, string cookie)
        => _escenario.PedirAsync(HttpMethod.Post, $"/casilla/notificaciones/{id}/abrir", _siembra.Subdominio, cookie: cookie);

    private Task<HttpResponseMessage> DescargarAsync(Guid expediente, Guid adjunto)
        => _escenario.PedirAsync(HttpMethod.Get, $"/expedientes/{expediente}/adjuntos/{adjunto}/contenido", _siembra.Subdominio, cookie: _siembra.CookieDeAdministrada);

    private async Task<Guid> RespuestaIdAsync(Guid expediente)
    {
        await using var conexion = await _escenario.AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand("SELECT id FROM adjuntos WHERE expediente_id = @e AND rol = 'respuesta'", conexion);
        comando.Parameters.AddWithValue("e", expediente);
        return (Guid)(await comando.ExecuteScalarAsync(Ct))!;
    }
}
