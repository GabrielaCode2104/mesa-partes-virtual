using System.Net;
using System.Text;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Gestion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Gestion;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Entidades;
using MesaPartes.Infrastructure.TareasEnSegundoPlano;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Notificaciones;

/// <summary>
/// T443 (enmienda 23; FR-244 a FR-252, FR-303 a FR-307, SC-208): <c>POST /gestion/expedientes/{id}/notificar</c> de punta a punta.
/// Mesa de partes o el responsable del área actual depositan la respuesta firmada en la casilla de la administrada con su constancia
/// de notificación y los avisos por correo y SMS en la bandeja de salida; la huella del documento se comprueba antes; el estado de
/// los avisos se lee de sus mensajes; hay una sola notificación de respuesta por expediente. También las vistas
/// <c>por_notificar</c> y <c>notificados</c> de la bandeja y el archivo del notificado. El reloj del escenario marca el martes
/// 01/12/2026 poco después de las 7:00 de Lima, antes de la apertura de las 8:00.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class NotificarEndpointTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Motivo = "Las notas de 5.º de primaria no están regularizadas.";
    private static readonly byte[] Certificado = Encoding.ASCII.GetBytes("%PDF-1.7\ncertificado de estudios\n%%EOF");
    private static readonly DateTimeOffset Apertura = new(2026, 12, 1, 13, 0, 0, TimeSpan.Zero);

    private EscenarioDeInvitaciones _escenario = null!;
    private SiembraDeGestion _siembra = null!;
    private CuentaDePrueba _director = null!;
    private string _cookieDeDirector = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, c =>
        {
            EscenarioDeInvitaciones.SubirLimites(c);
            c["Documentos:Almacen"] = "Memoria";
            c["Mensajeria:CanalSms"] = "Encendido"; // enmienda 30: con el canal apagado no hay SMS (NotificarTests lo cubre)
        });
        _siembra = await SiembraDeGestion.CrearAsync(_escenario, _escenario.InstitucionA, "70");
        _director = await _escenario.CrearCuentaAsync("70000004", "director70@ejemplo.pe", conSegundoFactor: true,
            rolDePersonal: Roles.Director, institucion: _escenario.InstitucionA);
        _cookieDeDirector = await _escenario.SesionActivaAsync(_director);
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    // ---------- notificar dentro y fuera del horario ----------

    [Fact]
    public async Task Fuera_del_horario_mesa_de_partes_notifica_y_surte_efecto_a_la_apertura_con_su_constancia()
    {
        var (expediente, version) = await ResueltoAsync();

        var prevista = (await _siembra.ExpedienteDeGestionAsync(expediente)).GetProperty("notificacionPrevista");
        Assert.Equal("r•••••@ejemplo.pe", prevista.GetProperty("correoOculto").GetString());
        Assert.Equal("9•• ••• 321", prevista.GetProperty("celularOculto").GetString());
        Assert.Equal(Apertura, prevista.GetProperty("surteEfectoEn").GetDateTimeOffset());
        Assert.False(prevista.GetProperty("dentroDelHorario").GetBoolean());
        var depositada = _escenario.Reloj.AhoraUtc; // antes de las 8:00 de Lima; iniciar sesión lo adelanta unos segundos

        var respuesta = await NotificarAsync(expediente, version);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("notificado", cuerpo.GetProperty("estado").GetString());
        Assert.Equal(version + 1, cuerpo.GetProperty("version").GetInt32());
        Assert.False(cuerpo.TryGetProperty("notificacionPrevista", out _));
        Assert.Equal("notificado", cuerpo.GetProperty("movimientos").EnumerateArray().Last().GetProperty("accion").GetString());
        Assert.Contains("archivar", cuerpo.GetProperty("accionesPermitidas").EnumerateArray().Select(a => a.GetString()));
        var notificacion = cuerpo.GetProperty("notificacion");
        Assert.True(depositada < Apertura);
        Assert.Equal(depositada, notificacion.GetProperty("depositadaEn").GetDateTimeOffset());
        Assert.Equal(Apertura, notificacion.GetProperty("surteEfectoEn").GetDateTimeOffset());
        Assert.Matches("^[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}$", notificacion.GetProperty("codigoConstancia").GetString()!);
        Assert.False(notificacion.TryGetProperty("primeraLecturaEn", out _));
        var plazo = notificacion.GetProperty("plazoConfirmacionHasta").GetDateTimeOffset();
        Assert.True(plazo > Apertura);
        Assert.Equal(22, plazo.UtcDateTime.Hour); // al cierre de las 17:00 de Lima
        Assert.Equal("pendiente", notificacion.GetProperty("avisoCorreo").GetString());
        Assert.Equal("pendiente", notificacion.GetProperty("avisoSms").GetString());

        var id = await NotificacionDeRespuestaAsync(expediente);
        Assert.Equal(notificacion.GetProperty("constanciaId").GetGuid(), await EscalarGuidAsync(
            $"SELECT id FROM constancias WHERE tipo = 'notificacion' AND referencia_id = '{id}'"));
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM notificaciones_casilla n WHERE n.id = '{id}' AND n.surte_efecto_en = '{Apertura:O}' " +
            $"AND n.adjunto_id = (SELECT id FROM adjuntos WHERE expediente_id = '{expediente}' AND rol = 'respuesta')"));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = 'expediente.notificado' AND entidad_id = '{expediente}'"));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = 'notificacion.depositada' AND entidad_id = '{id}'"));
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM auditoria WHERE accion = 'constancia.emitida' AND entidad_id = '{notificacion.GetProperty("constanciaId").GetGuid()}'"));
    }

    [Fact]
    public async Task Dentro_del_horario_el_responsable_del_area_actual_notifica_y_surte_efecto_al_depositarse()
    {
        _escenario.Reloj.Fijar(new DateTimeOffset(2026, 12, 1, 15, 0, 0, TimeSpan.Zero)); // 10:00 de Lima
        await _siembra.RenovarSesionesAsync();
        _cookieDeDirector = await _escenario.SesionActivaAsync(_director);
        var (expediente, version) = await ResueltoAsync();
        var dentro = _escenario.Reloj.AhoraUtc; // iniciar sesión adelanta el reloj unos segundos; desde aquí no se mueve

        var prevista = (await ExpedienteAsync(expediente, _siembra.CookieDeResponsable)).GetProperty("notificacionPrevista");
        Assert.True(prevista.GetProperty("dentroDelHorario").GetBoolean());
        Assert.Equal(dentro, prevista.GetProperty("surteEfectoEn").GetDateTimeOffset());

        var respuesta = await NotificarAsync(expediente, version, _siembra.CookieDeResponsable);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var notificacion = (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("notificacion");
        Assert.Equal(dentro, notificacion.GetProperty("depositadaEn").GetDateTimeOffset());
        Assert.Equal(dentro, notificacion.GetProperty("surteEfectoEn").GetDateTimeOffset());
    }

    // ---------- los avisos ----------

    [Fact]
    public async Task Con_el_canal_encendido_un_celular_sin_verificar_no_recibe_el_SMS_ni_se_anuncia()
    {
        // Enmienda 30 (R-232): el celular de contacto nuevo no se verifica; un número mal escrito no debe avisar a un tercero.
        await using (var ambito = _escenario.Ambito(_escenario.InstitucionA))
        {
            await ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>().Set<MesaPartes.Infrastructure.Identidad.Usuario>()
                .Where(u => u.Id == _siembra.Administrada.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.CelularVerificado, false), Ct);
        }

        var (expediente, version) = await ResueltoAsync();
        var prevista = (await _siembra.ExpedienteDeGestionAsync(expediente)).GetProperty("notificacionPrevista");
        Assert.False(prevista.TryGetProperty("celularOculto", out _));

        var respuesta = await NotificarAsync(expediente, version);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.False((await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("notificacion").TryGetProperty("avisoSms", out _));
        var (_, smsId) = await MensajesDeLaRespuestaAsync(expediente);
        Assert.Null(smsId);
    }

    [Fact]
    public async Task Los_dos_avisos_quedan_en_la_bandeja_de_salida_con_el_numero_y_el_efecto_sin_el_resultado_ni_el_motivo()
    {
        var (expediente, version) = await ResueltoAsync("denegado", Motivo);

        Assert.Equal(HttpStatusCode.OK, (await NotificarAsync(expediente, version)).StatusCode);

        var numero = (await _siembra.ExpedienteDeGestionAsync(expediente)).GetProperty("numero").GetString()!;
        var (correoId, smsId) = await MensajesDeLaRespuestaAsync(expediente);
        await using (var ambito = _escenario.Ambito(_escenario.InstitucionA))
        {
            var avisos = await ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>().Set<MensajeSaliente>().AsNoTracking()
                .Where(m => m.Plantilla == PlantillasDeGestion.RespuestaNotificada)
                .ToListAsync(Ct);
            Assert.Equal([correoId, smsId!.Value], avisos.OrderBy(m => m.Canal).Select(m => m.Id));
            Assert.Equal(_siembra.Administrada.Correo, Assert.Single(avisos, m => m.Canal == MensajeSaliente.CanalCorreo).DestinatarioEnClaro);
            Assert.Equal("987654321", Assert.Single(avisos, m => m.Canal == MensajeSaliente.CanalSms).DestinatarioEnClaro);
            Assert.All(avisos, m =>
            {
                Assert.NotNull(m.PublicadoEn);
                var parametros = JsonSerializer.Deserialize<Dictionary<string, string>>(m.ParametrosEnClaro!)!;
                Assert.Equal(numero, parametros["numero"]);
                Assert.Equal("01/12/2026 8:00 a. m.", parametros["surte_efecto"]);
                SinResultadoNiMotivoNiNombres(m.ParametrosEnClaro!);
            });
        }

        // El texto que sale por cada canal, con la plantilla de la respuesta.
        await _escenario.EnviarMensajesPendientesAsync();
        // El aviso de la presentación también lleva el número; los de la respuesta dicen que la respuesta está en la casilla.
        var enviados = _escenario.Buzon.Mensajes
            .Where(m => m.Texto.Contains(numero, StringComparison.Ordinal) && m.Texto.Contains("respuesta de su expediente", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.Equal([CanalDeMensaje.Correo, CanalDeMensaje.Sms], enviados.Select(m => m.Canal).Order());
        Assert.All(enviados, m =>
        {
            Assert.Contains("01/12/2026", m.Texto, StringComparison.Ordinal);
            SinResultadoNiMotivoNiNombres($"{m.Asunto} {m.Texto}");
        });
    }

    [Fact]
    public async Task Un_aviso_que_falla_mantiene_el_deposito_y_figura_fallido_en_la_gestion_y_en_la_casilla()
    {
        var (expediente, version) = await ResueltoAsync();
        Assert.Equal(HttpStatusCode.OK, (await NotificarAsync(expediente, version)).StatusCode);
        var (correoId, smsId) = await MensajesDeLaRespuestaAsync(expediente);

        await EnviarAsync(correoId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => EnviarAsync(smsId!.Value, new SmsQueFalla()));

        var gestion = await _siembra.ExpedienteDeGestionAsync(expediente);
        Assert.Equal("notificado", gestion.GetProperty("estado").GetString());
        Assert.Equal("enviado", gestion.GetProperty("notificacion").GetProperty("avisoCorreo").GetString());
        Assert.Equal("fallido", gestion.GetProperty("notificacion").GetProperty("avisoSms").GetString());
        var enLaCasilla = await RespuestaEnLaCasillaAsync();
        Assert.Equal("enviado", enLaCasilla.GetProperty("avisoCorreo").GetString());
        Assert.Equal("fallido", enLaCasilla.GetProperty("avisoSms").GetString());
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM notificaciones_casilla WHERE expediente_id = '{expediente}' AND tipo = 'respuesta'"));
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM auditoria WHERE accion = 'notificacion.aviso_fallido'"));
    }

    [Fact]
    public async Task Al_agotar_los_intentos_de_un_aviso_se_registra_notificacion_aviso_fallido()
    {
        var (expediente, version) = await ResueltoAsync();
        Assert.Equal(HttpStatusCode.OK, (await NotificarAsync(expediente, version)).StatusCode);
        var (_, smsId) = await MensajesDeLaRespuestaAsync(expediente);
        var id = await NotificacionDeRespuestaAsync(expediente);

        for (var intento = 1; intento < EnvioDeMensajesJob.MaximoDeIntentos; intento++)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => EnviarAsync(smsId!.Value, new SmsQueFalla()));
            Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM auditoria WHERE accion = 'notificacion.aviso_fallido'"));
        }

        await EnviarAsync(smsId!.Value, new SmsQueFalla()); // el último intento deja el mensaje fallido sin lanzar

        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM mensajes_salientes WHERE id = '{smsId}' AND estado = 'fallido'"));
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM auditoria WHERE accion = 'notificacion.aviso_fallido' AND entidad_tipo = 'notificacion' AND entidad_id = '{id}' " +
            $"AND resultado = 'fallo' AND institucion_id = '{_escenario.InstitucionA}'"));
        Assert.Equal("fallido", (await _siembra.ExpedienteDeGestionAsync(expediente)).GetProperty("notificacion").GetProperty("avisoSms").GetString());
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM notificaciones_casilla WHERE id = '{id}'"));
    }

    // ---------- rechazos ----------

    [Fact]
    public async Task El_director_y_el_responsable_de_otra_area_reciben_403_sin_permiso()
    {
        var (expediente, version) = await ResueltoAsync();
        var otro = await _escenario.CrearCuentaAsync("70000005", "responsable-otra70@ejemplo.pe", conSegundoFactor: true,
            rolDePersonal: Roles.ResponsableDeArea, institucion: _escenario.InstitucionA);
        var cookieDeOtro = await _escenario.SesionActivaAsync(otro);

        await SinNotificarAsync(await NotificarAsync(expediente, version, _cookieDeDirector), HttpStatusCode.Forbidden, "sin_permiso", expediente);
        await SinNotificarAsync(await NotificarAsync(expediente, version, cookieDeOtro), HttpStatusCode.Forbidden, "sin_permiso", expediente);
        Assert.False((await ExpedienteAsync(expediente, _cookieDeDirector)).TryGetProperty("notificacionPrevista", out _));
        Assert.False((await ExpedienteAsync(expediente, cookieDeOtro)).TryGetProperty("notificacionPrevista", out _));
    }

    [Fact]
    public async Task Quien_es_el_solicitante_o_el_beneficiario_recibe_403_expediente_propio()
    {
        var (otraMesa, cookieDeOtraMesa) = await MesaConCasillaAsync();
        var suyo = await _siembra.PresentarAsync(cookieDeOtraMesa);
        var versionDelSuyo = await _siembra.ResueltoAsync(suyo, _cookieDeDirector, Certificado);
        var deSuHijo = await _siembra.PresentarAsync(cuerpo: new
        {
            tramiteId = _siembra.Tramite,
            paraQuien = "representacion",
            beneficiario = new { nombres = "Hijo de la mesa", dni = otraMesa.Dni, situacion = "estudiante", grado = "3.º de secundaria" },
            relacion = "madre",
        });
        var versionDeSuHijo = await _siembra.ResueltoAsync(deSuHijo, _cookieDeDirector, Certificado);

        await SinNotificarAsync(await NotificarAsync(suyo, versionDelSuyo, cookieDeOtraMesa), HttpStatusCode.Forbidden, "expediente_propio", suyo);
        await SinNotificarAsync(await NotificarAsync(deSuHijo, versionDeSuHijo, cookieDeOtraMesa), HttpStatusCode.Forbidden, "expediente_propio", deSuHijo);
    }

    [Fact]
    public async Task Si_el_documento_guardado_cambio_responde_409_documento_alterado_auditado_y_sin_cambios()
    {
        var (expediente, version) = await ResueltoAsync();
        await ReemplazarRespuestaEnElAlmacenAsync(expediente, Encoding.ASCII.GetBytes("%PDF-1.7\ncertificado alterado\n%%EOF"));

        var respuesta = await NotificarAsync(expediente, version);

        await SinNotificarAsync(respuesta, HttpStatusCode.Conflict, "documento_alterado", expediente);
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM expedientes WHERE id = '{expediente}' AND version = {version}"));
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM auditoria WHERE accion = 'firma.alteracion_detectada' AND entidad_tipo = 'firma' " +
            $"AND entidad_id = (SELECT id FROM firmas WHERE expediente_id = '{expediente}')"));
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = 'expediente.notificado'"));
    }

    [Fact]
    public async Task Notificar_un_expediente_que_no_esta_resuelto_responde_409_transicion_no_permitida()
    {
        var expediente = await _siembra.PresentarAsync();
        var version = await _siembra.ParaAprobacionAsync(expediente, Certificado);

        var respuesta = await NotificarAsync(expediente, version);

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("transicion_no_permitida", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString());
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM notificaciones_casilla WHERE expediente_id = '{expediente}'"));
    }

    // ---------- una sola notificación de respuesta (FR-307) ----------

    [Fact]
    public async Task Dos_notificaciones_simultaneas_dejan_una_sola_y_la_otra_responde_409_conflicto_de_estado()
    {
        var (expediente, version) = await ResueltoAsync();

        var respuestas = await Task.WhenAll(
            NotificarAsync(expediente, version, _siembra.CookieDeMesa),
            NotificarAsync(expediente, version, _siembra.CookieDeResponsable));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], respuestas.Select(r => r.StatusCode).Order());
        var perdedora = respuestas.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal("conflicto_de_estado", (await EscenarioDeInvitaciones.JsonAsync(perdedora)).GetProperty("codigo").GetString());
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM notificaciones_casilla WHERE expediente_id = '{expediente}' AND tipo = 'respuesta'"));
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM constancias c JOIN notificaciones_casilla n ON n.id = c.referencia_id WHERE c.tipo = 'notificacion' AND n.expediente_id = '{expediente}'"));
        Assert.Equal(2, await _escenario.ContarAsync($"SELECT count(*) FROM mensajes_salientes WHERE plantilla = '{PlantillasDeGestion.RespuestaNotificada}'"));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM movimientos WHERE expediente_id = '{expediente}' AND accion = 'notificado'"));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = 'expediente.notificado' AND entidad_id = '{expediente}'"));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = 'expediente.conflicto_de_estado' AND entidad_id = '{expediente}'"));
    }

    [Fact]
    public async Task Una_segunda_notificacion_de_respuesta_del_mismo_expediente_insertada_por_SQL_choca_con_el_indice_unico()
    {
        var (expediente, version) = await ResueltoAsync();
        Assert.Equal(HttpStatusCode.OK, (await NotificarAsync(expediente, version)).StatusCode);
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand(
            "INSERT INTO notificaciones_casilla SELECT * FROM jsonb_populate_record(NULL::notificaciones_casilla, " +
            "(SELECT to_jsonb(n) || jsonb_build_object('id', gen_random_uuid(), 'mensaje_correo_id', NULL, 'mensaje_sms_id', NULL) " +
            "FROM notificaciones_casilla n WHERE n.expediente_id = @e AND n.tipo = 'respuesta'))", propietario);
        comando.Parameters.AddWithValue("e", expediente);

        var error = await Assert.ThrowsAsync<PostgresException>(() => comando.ExecuteNonQueryAsync(Ct));

        Assert.Equal("23505", error.SqlState);
        Assert.Equal("ux_notificaciones_casilla_respuesta", error.ConstraintName);
    }

    // ---------- bandejas por_notificar y notificados ----------

    [Fact]
    public async Task Por_notificar_y_notificados_son_de_mesa_de_partes_y_del_responsable_de_su_area_y_el_director_recibe_403()
    {
        var (expediente, version) = await ResueltoAsync();
        var otro = await _escenario.CrearCuentaAsync("70000005", "responsable-otra70@ejemplo.pe", conSegundoFactor: true,
            rolDePersonal: Roles.ResponsableDeArea, institucion: _escenario.InstitucionA);
        var cookieDeOtro = await _escenario.SesionActivaAsync(otro);

        Assert.Contains(expediente, await _siembra.BandejaAsync("por_notificar"));
        Assert.Contains(expediente, await _siembra.BandejaAsync("por_notificar", _siembra.CookieDeResponsable));
        Assert.DoesNotContain(expediente, await _siembra.BandejaAsync("por_notificar", cookieDeOtro));
        Assert.Empty(await _siembra.BandejaAsync("notificados"));
        await SinPermisoEnLaBandejaAsync("por_notificar", _cookieDeDirector);

        Assert.Equal(HttpStatusCode.OK, (await NotificarAsync(expediente, version)).StatusCode);

        Assert.Empty(await _siembra.BandejaAsync("por_notificar"));
        Assert.Contains(expediente, await _siembra.BandejaAsync("notificados"));
        Assert.Contains(expediente, await _siembra.BandejaAsync("notificados", _siembra.CookieDeResponsable));
        Assert.DoesNotContain(expediente, await _siembra.BandejaAsync("notificados", cookieDeOtro));
        await SinPermisoEnLaBandejaAsync("notificados", _cookieDeDirector);
    }

    // ---------- archivar el notificado ----------

    [Fact]
    public async Task Mesa_de_partes_archiva_el_notificado_con_motivo_y_la_vista_conserva_la_notificacion()
    {
        var (expediente, version) = await ResueltoAsync();
        Assert.Equal(HttpStatusCode.OK, (await NotificarAsync(expediente, version)).StatusCode);

        var archivado = await _siembra.AccionAsync(expediente, "archivar", new { versionEsperada = version + 1, motivo = "  Trámite concluido.  " });

        Assert.Equal(HttpStatusCode.OK, archivado.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(archivado);
        Assert.Equal("archivado", cuerpo.GetProperty("estado").GetString());
        var ultimo = cuerpo.GetProperty("movimientos").EnumerateArray().Last();
        Assert.Equal("archivado", ultimo.GetProperty("accion").GetString());
        Assert.Equal("Trámite concluido.", ultimo.GetProperty("comentario").GetString());
        Assert.True(cuerpo.TryGetProperty("notificacion", out _));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = 'expediente.archivado' AND entidad_id = '{expediente}'"));
    }

    [Fact]
    public async Task Archivar_sin_motivo_o_un_resuelto_sin_notificar_se_rechaza_sin_cambios()
    {
        var (expediente, version) = await ResueltoAsync();

        var sinNotificar = await _siembra.AccionAsync(expediente, "archivar", new { versionEsperada = version, motivo = "Trámite concluido." });
        Assert.Equal(HttpStatusCode.Conflict, sinNotificar.StatusCode);
        Assert.Equal("transicion_no_permitida", (await EscenarioDeInvitaciones.JsonAsync(sinNotificar)).GetProperty("codigo").GetString());

        Assert.Equal(HttpStatusCode.OK, (await NotificarAsync(expediente, version)).StatusCode);
        var sinMotivo = await _siembra.AccionAsync(expediente, "archivar", new { versionEsperada = version + 1, motivo = "   " });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinMotivo.StatusCode);
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM expedientes WHERE id = '{expediente}' AND estado = 'notificado'"));
    }

    // ---------- ayudantes ----------

    private async Task<(Guid Expediente, int Version)> ResueltoAsync(string resultado = "aprobado", string? motivo = null)
    {
        var expediente = await _siembra.PresentarAsync();
        return (expediente, await _siembra.ResueltoAsync(expediente, _cookieDeDirector, Certificado, resultado, motivo));
    }

    private Task<HttpResponseMessage> NotificarAsync(Guid expediente, int version, string? cookie = null)
        => _siembra.AccionAsync(expediente, "notificar", new { versionEsperada = version }, cookie ?? _siembra.CookieDeMesa);

    private async Task<JsonElement> ExpedienteAsync(Guid expediente, string cookie)
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, $"/gestion/expedientes/{expediente}", _siembra.Subdominio, cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return await EscenarioDeInvitaciones.JsonAsync(respuesta);
    }

    /// <summary>La notificación de respuesta tal como la lista la casilla de la administrada.</summary>
    private async Task<JsonElement> RespuestaEnLaCasillaAsync()
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, "/casilla/notificaciones?tipo=respuesta", _siembra.Subdominio, cookie: _siembra.CookieDeAdministrada);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return Assert.Single((await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("notificaciones").EnumerateArray().ToList());
    }

    /// <summary>El rechazo con su código, sin notificación, constancia, mensajes ni movimiento, y con el expediente aún resuelto.</summary>
    private async Task SinNotificarAsync(HttpResponseMessage respuesta, HttpStatusCode estado, string codigo, Guid expediente)
    {
        Assert.Equal(estado, respuesta.StatusCode);
        Assert.Equal(codigo, (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString());
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM notificaciones_casilla WHERE expediente_id = '{expediente}'"));
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM mensajes_salientes WHERE plantilla = '{PlantillasDeGestion.RespuestaNotificada}'"));
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM movimientos WHERE expediente_id = '{expediente}' AND accion = 'notificado'"));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM expedientes WHERE id = '{expediente}' AND estado = 'resuelto'"));
    }

    private async Task SinPermisoEnLaBandejaAsync(string vista, string cookie)
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, $"/gestion/bandeja?vista={vista}", _siembra.Subdominio, cookie: cookie);
        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Equal("sin_permiso", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString());
    }

    private static void SinResultadoNiMotivoNiNombres(string texto)
    {
        foreach (var prohibido in new[] { "aprob", "deneg", "regularizadas", "Rosa", "Quispe" })
        {
            Assert.DoesNotContain(prohibido, texto, StringComparison.OrdinalIgnoreCase);
        }
    }

    private Task<Guid> NotificacionDeRespuestaAsync(Guid expediente)
        => EscalarGuidAsync($"SELECT id FROM notificaciones_casilla WHERE expediente_id = '{expediente}' AND tipo = 'respuesta'");

    /// <summary>Los mensajes de la bandeja de salida que anotó la notificación de la respuesta (FR-306).</summary>
    private async Task<(Guid Correo, Guid? Sms)> MensajesDeLaRespuestaAsync(Guid expediente)
    {
        await using var conexion = await _escenario.AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand(
            "SELECT mensaje_correo_id, mensaje_sms_id FROM notificaciones_casilla WHERE expediente_id = @e AND tipo = 'respuesta'", conexion);
        comando.Parameters.AddWithValue("e", expediente);
        await using var lector = await comando.ExecuteReaderAsync(Ct);
        Assert.True(await lector.ReadAsync(Ct));
        return (lector.GetGuid(0), lector.IsDBNull(1) ? null : lector.GetGuid(1));
    }

    private async Task<Guid> EscalarGuidAsync(string sql)
    {
        await using var conexion = await _escenario.AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand(sql, conexion);
        return (Guid)(await comando.ExecuteScalarAsync(Ct))!;
    }

    /// <summary>Ejecuta el trabajo de envío de un mensaje como Hangfire; con <paramref name="sms"/>, ese proveedor de SMS.</summary>
    private async Task EnviarAsync(Guid mensajeId, IEnviadorDeSms? sms = null)
    {
        await using var ambito = _escenario.Servicios.CreateAsyncScope();
        var trabajo = sms is null
            ? ambito.ServiceProvider.GetRequiredService<EnvioDeMensajesJob>()
            : ActivatorUtilities.CreateInstance<EnvioDeMensajesJob>(ambito.ServiceProvider, sms);
        await trabajo.EnviarAsync(mensajeId, _escenario.InstitucionA, Ct);
    }

    /// <summary>Otra persona de mesa de partes con casilla, que puede presentar trámites propios (FR-240).</summary>
    private async Task<(CuentaDePrueba Cuenta, string Cookie)> MesaConCasillaAsync()
    {
        var cuenta = await _escenario.CrearCuentaAsync("70000006", "mesa2-70@ejemplo.pe", conSegundoFactor: true,
            rolDePersonal: Roles.MesaDePartes, institucion: _escenario.InstitucionA);
        await using (var ambito = _escenario.Ambito(_escenario.InstitucionA))
        {
            var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
            db.Set<Casilla>().Add(Casilla.Activar(_escenario.InstitucionA, cuenta.Id, _escenario.Reloj.AhoraUtc));
            await db.SaveChangesAsync(Ct);
        }

        return (cuenta, await _escenario.SesionActivaAsync(cuenta));
    }

    private async Task ReemplazarRespuestaEnElAlmacenAsync(Guid expediente, byte[] contenido)
    {
        await using var conexion = await _escenario.AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand(
            "SELECT id, clave_objeto FROM adjuntos WHERE expediente_id = @e AND rol = 'respuesta' ORDER BY subido_en DESC LIMIT 1", conexion);
        comando.Parameters.AddWithValue("e", expediente);
        Guid id;
        string clave;
        await using (var lector = await comando.ExecuteReaderAsync(Ct))
        {
            Assert.True(await lector.ReadAsync(Ct));
            (id, clave) = (lector.GetGuid(0), lector.GetString(1));
        }

        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        await ambito.ServiceProvider.GetRequiredService<IAlmacenDeDocumentos>().GuardarAsync(_escenario.InstitucionA, id, clave, contenido, Ct);
    }

    /// <summary>Proveedor de SMS que siempre falla, para agotar los intentos del aviso.</summary>
    private sealed class SmsQueFalla : IEnviadorDeSms
    {
        public Task EnviarAsync(MensajeDeSms mensaje, CancellationToken cancelacion)
            => throw new InvalidOperationException("Fallo simulado del proveedor de SMS.");
    }
}
