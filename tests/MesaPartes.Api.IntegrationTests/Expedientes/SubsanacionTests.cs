using System.Net;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Gestion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Presentacion;
using MesaPartes.Api.IntegrationTests.Soporte;

namespace MesaPartes.Api.IntegrationTests.Expedientes;

/// <summary>
/// T282 (FR-215, FR-231, FR-233, FR-263): observación y subsanación con la API real y PostgreSQL. Mesa de partes observa, la
/// administrada ve la observación en su seguimiento sin los comentarios internos, sube el documento corregido y subsana dentro del
/// plazo, que se reanuda. Fallan hasta que T288, T289 y T290 creen la subsanación, las tablas y los endpoints.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class SubsanacionTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private EscenarioDeInvitaciones _escenario = null!;
    private SiembraDeGestion _siembra = null!;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, c =>
        {
            EscenarioDeInvitaciones.SubirLimites(c);
            c["Documentos:Almacen"] = "Memoria";
        });
        _siembra = await SiembraDeGestion.CrearAsync(_escenario, _escenario.InstitucionA, "70");
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    private string Sub => _siembra.Subdominio;

    private async Task<HttpResponseMessage> SeguimientoAsync(Guid expediente, string? cookie = null)
        => await _escenario.PedirAsync(HttpMethod.Get, $"/expedientes/{expediente}", Sub, cookie: cookie ?? _siembra.CookieDeAdministrada);

    private async Task<JsonElement> SeguimientoJsonAsync(Guid expediente)
    {
        var respuesta = await SeguimientoAsync(expediente);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return await EscenarioDeInvitaciones.JsonAsync(respuesta);
    }

    private static DateTimeOffset? VenceEn(JsonElement seguimiento)
        => seguimiento.TryGetProperty("venceEn", out var vence) && vence.ValueKind != JsonValueKind.Null ? vence.GetDateTimeOffset() : null;

    private static async Task<string?> CodigoAsync(HttpResponseMessage respuesta)
        => (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString();

    private Task<long> ContarAsync(string sql) => _escenario.ContarAsync(sql);

    [Fact]
    public async Task El_seguimiento_de_un_observado_muestra_la_observacion_sin_los_comentarios_internos()
    {
        var expediente = await _siembra.PresentarAsync();
        await _siembra.VerificarYDerivarAsync(expediente, "Nota interna para el área.");
        var devuelto = await _siembra.AccionAsync(expediente, "devolver", new { versionEsperada = 2, motivo = "Motivo interno de la devolución." }, _siembra.CookieDeResponsable);
        Assert.Equal(HttpStatusCode.OK, devuelto.StatusCode);
        await _siembra.ObservarAsync(expediente, "La solicitud no tiene firma.");

        var respuesta = await SeguimientoAsync(expediente);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var texto = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("Nota interna", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Motivo interno", texto, StringComparison.Ordinal);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("observado", cuerpo.GetProperty("estado").GetString());
        Assert.True(cuerpo.GetProperty("plazoSuspendido").GetBoolean());
        var observacion = cuerpo.GetProperty("observacion");
        Assert.Equal("La solicitud no tiene firma.", observacion.GetProperty("motivo").GetString());
        Assert.Equal(["Solicitud firmada"], observacion.GetProperty("requisitos").EnumerateArray().Select(r => r.GetString()));
        Assert.True(observacion.GetProperty("subsanarHasta").GetDateTimeOffset() > _escenario.Reloj.AhoraUtc);
        Assert.False(observacion.GetProperty("vencida").GetBoolean());
    }

    [Fact]
    public async Task Subsanar_en_plazo_vuelve_a_revision_y_reanuda_el_plazo_suspendido()
    {
        var expediente = await _siembra.PresentarAsync();
        var venciaEn = VenceEn(await SeguimientoJsonAsync(expediente))!.Value;
        await _siembra.ObservarAsync(expediente);
        Assert.Null(VenceEn(await SeguimientoJsonAsync(expediente)));

        _escenario.Reloj.Avanzar(TimeSpan.FromDays(1));
        await _siembra.RenovarSesionesAsync();
        var subsanado = await _siembra.SubsanarConUnaCorreccionAsync(expediente);

        Assert.Equal("en_revision", subsanado.GetProperty("estado").GetString());
        Assert.False(subsanado.GetProperty("plazoSuspendido").GetBoolean());
        Assert.True(VenceEn(subsanado) > venciaEn);
        Assert.Contains(expediente, await _siembra.BandejaAsync("en_revision"));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM adjuntos WHERE expediente_id = '{expediente}' AND rol = 'subsanacion'"));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM observaciones WHERE expediente_id = '{expediente}' AND estado = 'subsanada'"));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = 'expediente.subsanado' AND entidad_id = '{expediente}'"));
    }

    [Fact]
    public async Task El_comentario_de_la_subsanacion_queda_cifrado_en_la_hoja_de_ruta_que_ve_el_personal()
    {
        // T391 (enmienda 13): SubsanarAsync de la siembra envía «Adjunto la solicitud firmada.».
        var expediente = await _siembra.PresentarAsync();
        await _siembra.ObservarAsync(expediente);

        var seguimiento = await _siembra.SubsanarConUnaCorreccionAsync(expediente);
        var gestion = await _siembra.ExpedienteDeGestionAsync(expediente);

        var subsanado = Assert.Single(gestion.GetProperty("movimientos").EnumerateArray(), m => m.GetProperty("accion").GetString() == "subsanado");
        Assert.Equal("Adjunto la solicitud firmada.", subsanado.GetProperty("comentario").GetString());
        Assert.DoesNotContain("Adjunto la solicitud", seguimiento.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(1, await ContarAsync(
            $"SELECT count(*) FROM movimientos WHERE expediente_id = '{expediente}' AND accion = 'subsanado' AND comentario IS NOT NULL"));
        Assert.Equal(0, await ContarAsync(
            $"SELECT count(*) FROM movimientos WHERE position(convert_to('solicitud firmada', 'UTF8') in comentario) > 0"));
    }

    [Fact]
    public async Task Un_expediente_puede_observarse_y_subsanarse_varias_veces()
    {
        var expediente = await _siembra.PresentarAsync();

        await _siembra.ObservarAsync(expediente, "La solicitud no tiene firma.");
        await _siembra.SubsanarConUnaCorreccionAsync(expediente);
        await _siembra.ObservarAsync(expediente, "La firma no es legible.");
        var segunda = await SeguimientoJsonAsync(expediente);
        var subsanado = await _siembra.SubsanarConUnaCorreccionAsync(expediente);

        Assert.Equal("La firma no es legible.", segunda.GetProperty("observacion").GetProperty("motivo").GetString());
        Assert.Equal("en_revision", subsanado.GetProperty("estado").GetString());
        Assert.Equal(2, await ContarAsync($"SELECT count(*) FROM observaciones WHERE expediente_id = '{expediente}' AND estado = 'subsanada'"));
        Assert.Equal(2, await ContarAsync($"SELECT count(*) FROM adjuntos WHERE expediente_id = '{expediente}' AND rol = 'subsanacion'"));
    }

    [Fact]
    public async Task El_documento_corregido_reemplaza_al_original_del_requisito_y_la_hoja_de_ruta_muestra_lo_observado_y_lo_subsanado()
    {
        // Enmienda 19 (T399, FR-292).
        var expediente = await _siembra.PresentarAsync();
        await _siembra.ObservarAsync(expediente);
        var clave = (await SeguimientoJsonAsync(expediente)).GetProperty("observacion").GetProperty("requisitosObservados")[0];
        var requisito = Guid.Parse(clave.GetProperty("clave").GetString()!);

        var ajeno = await _siembra.SubirCorreccionAsync(expediente, _siembra.CookieDeAdministrada, requisitoId: Guid.NewGuid());
        var enviada = await _siembra.SubirCorreccionAsync(expediente, _siembra.CookieDeAdministrada, requisitoId: requisito);
        var noEnviada = await _siembra.SubirCorreccionAsync(expediente, _siembra.CookieDeAdministrada, requisitoId: requisito);
        var idEnviada = (await EscenarioDeInvitaciones.JsonAsync(enviada)).GetProperty("id").GetGuid();
        var idNoEnviada = (await EscenarioDeInvitaciones.JsonAsync(noEnviada)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await _siembra.SubsanarAsync(expediente, _siembra.CookieDeAdministrada, idEnviada)).StatusCode);
        var vista = await _siembra.ExpedienteDeGestionAsync(expediente);

        Assert.True(clave.TryGetProperty("nombreDocumento", out _));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, ajeno.StatusCode);
        Assert.Equal("validacion", await CodigoAsync(ajeno));
        var delRequisito = vista.GetProperty("adjuntos").EnumerateArray()
            .Where(a => a.TryGetProperty("requisitoId", out var id) && id.GetGuid() == requisito).ToList();
        Assert.Equal(2, delRequisito.Count);
        Assert.True(delRequisito.Single(a => a.GetProperty("rol").GetString() == "requisito").GetProperty("reemplazado").GetBoolean());
        var vigente = delRequisito.Single(a => a.GetProperty("rol").GetString() == "subsanacion");
        Assert.Equal(idEnviada, vigente.GetProperty("id").GetGuid());
        Assert.False(vigente.GetProperty("reemplazado").GetBoolean());
        Assert.DoesNotContain(vista.GetProperty("adjuntos").EnumerateArray(), a => a.GetProperty("id").GetGuid() == idNoEnviada);
        var movimientos = vista.GetProperty("movimientos").EnumerateArray().ToList();
        var observado = movimientos.Single(m => m.GetProperty("accion").GetString() == "observado");
        var subsanado = movimientos.Single(m => m.GetProperty("accion").GetString() == "subsanado");
        Assert.Equal([clave.GetProperty("texto").GetString()], observado.GetProperty("requisitosObservados").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal([idEnviada], subsanado.GetProperty("adjuntos").EnumerateArray().Select(a => a.GetGuid()));
        Assert.Equal(1, await ContarAsync(
            $"SELECT count(*) FROM observaciones WHERE expediente_id = '{expediente}' AND adjuntos_subsanacion = ARRAY['{idEnviada}']::uuid[] AND movimiento_subsanado_id IS NOT NULL"));
    }

    [Fact]
    public async Task Con_la_subsanacion_vencida_no_se_subsana_y_mesa_de_partes_la_archiva_como_no_presentada()
    {
        var expediente = await _siembra.PresentarAsync();
        var version = await _siembra.ObservarAsync(expediente);
        var subida = await _siembra.SubirCorreccionAsync(expediente, _siembra.CookieDeAdministrada);
        Assert.Equal(HttpStatusCode.Created, subida.StatusCode);
        var adjunto = (await EscenarioDeInvitaciones.JsonAsync(subida)).GetProperty("id").GetGuid();

        _escenario.Reloj.Avanzar(TimeSpan.FromDays(7));
        await _siembra.RenovarSesionesAsync();
        var seguimiento = await SeguimientoJsonAsync(expediente);
        var tarde = await _siembra.SubsanarAsync(expediente, _siembra.CookieDeAdministrada, adjunto);
        var bandeja = await _escenario.PedirAsync(HttpMethod.Get, "/gestion/bandeja?vista=observados", Sub, cookie: _siembra.CookieDeMesa);
        var archivado = await _siembra.AccionAsync(expediente, "archivar", new { versionEsperada = version, motivo = "No subsanó dentro del plazo." });

        Assert.True(seguimiento.GetProperty("observacion").GetProperty("vencida").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, tarde.StatusCode);
        var elemento = Assert.Single((await EscenarioDeInvitaciones.JsonAsync(bandeja)).GetProperty("elementos").EnumerateArray());
        Assert.True(elemento.GetProperty("subsanacionVencida").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, archivado.StatusCode);
        Assert.Equal("archivado", (await EscenarioDeInvitaciones.JsonAsync(archivado)).GetProperty("estado").GetString());
        Assert.Equal("archivado", (await SeguimientoJsonAsync(expediente)).GetProperty("estado").GetString());
    }

    [Fact]
    public async Task Subir_una_correccion_sin_observacion_pendiente_es_409_transicion_no_permitida()
    {
        var expediente = await _siembra.PresentarAsync();

        var respuesta = await _siembra.SubirCorreccionAsync(expediente, _siembra.CookieDeAdministrada);

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("transicion_no_permitida", await CodigoAsync(respuesta));
        Assert.Equal(0, await ContarAsync($"SELECT count(*) FROM adjuntos WHERE expediente_id = '{expediente}' AND rol = 'subsanacion'"));
    }

    [Fact]
    public async Task Otro_administrado_recibe_404_al_ver_subir_o_subsanar()
    {
        var expediente = await _siembra.PresentarAsync();
        await _siembra.ObservarAsync(expediente);
        var subida = await _siembra.SubirCorreccionAsync(expediente, _siembra.CookieDeAdministrada);
        var adjunto = (await EscenarioDeInvitaciones.JsonAsync(subida)).GetProperty("id").GetGuid();
        var (_, cookieDeOtro) = await SiembraDePresentacion.AdministradoConCasillaAsync(_escenario, _siembra.Institucion, "70888888", "otro70@ejemplo.pe");

        var ver = await SeguimientoAsync(expediente, cookieDeOtro);
        var subir = await _siembra.SubirCorreccionAsync(expediente, cookieDeOtro);
        var subsanar = await _siembra.SubsanarAsync(expediente, cookieDeOtro, adjunto);

        Assert.Equal(HttpStatusCode.NotFound, ver.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, subir.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, subsanar.StatusCode);
        Assert.Equal("observado", (await SeguimientoJsonAsync(expediente)).GetProperty("estado").GetString());
    }
}
