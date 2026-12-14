using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Gestion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Expedientes;
using MesaPartes.Application.Gestion;
using MesaPartes.Application.Notificaciones;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Notificaciones;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Aislamiento;

/// <summary>
/// T407 (enmienda 20, FR-294, RNF-18): <c>notificaciones_casilla</c> con datos de dos instituciones, como las tablas de T283. En
/// cada institución mesa de partes observa por la API un expediente de la administrada, y la observación se deposita en su
/// casilla. El reloj del escenario marca el martes 01/12/2026 a las 7:00 de Lima, antes de la apertura: la notificación surte
/// efecto ese día a las 8:00.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class NotificacionesAislamientoTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset SurteEfecto = new(2026, 12, 1, 13, 0, 0, TimeSpan.Zero);

    private EscenarioDeInvitaciones _escenario = null!;
    private SiembraDeGestion _a = null!;
    private SiembraDeGestion _b = null!;
    private Guid _observadoDeA;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, c =>
        {
            EscenarioDeInvitaciones.SubirLimites(c);
            c["Documentos:Almacen"] = "Memoria";
            c["Mensajeria:CanalSms"] = "Encendido"; // enmienda 30: las notificaciones de esta prueba tienen SMS
        });
        _a = await SiembraDeGestion.CrearAsync(_escenario, _escenario.InstitucionA, "70");
        _b = await SiembraDeGestion.CrearAsync(_escenario, _escenario.InstitucionB, "80");
        _observadoDeA = await _a.PresentarAsync();
        await _a.ObservarAsync(_observadoDeA);
        await _b.ObservarAsync(await _b.PresentarAsync());
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    // ---------- la tabla ----------

    [Fact]
    public async Task Con_la_variable_de_una_institucion_el_SQL_directo_solo_ve_sus_notificaciones()
    {
        await using var comoB = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionB);

        Assert.Equal(1, await EscalarAsync(comoB, "SELECT count(*) FROM notificaciones_casilla"));
        Assert.Equal(0, await EscalarAsync(comoB, "SELECT count(*) FROM notificaciones_casilla WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
    }

    [Fact]
    public async Task Sin_variable_o_con_contexto_de_plataforma_la_aplicacion_no_ve_ninguna_notificacion()
    {
        await using var sinContexto = await _escenario.AbrirComoAplicacionSinContextoAsync();
        await using var plataforma = await _escenario.AbrirComoAplicacionAsync("plataforma", null);

        Assert.Equal(0, await EscalarAsync(sinContexto, "SELECT count(*) FROM notificaciones_casilla"));
        Assert.Equal(0, await EscalarAsync(plataforma, "SELECT count(*) FROM notificaciones_casilla"));
    }

    [Fact]
    public async Task Modificar_o_borrar_notificaciones_de_otra_institucion_no_afecta_a_ninguna()
    {
        await using var comoB = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionB);

        Assert.Equal(0, await EjecutarAsync(comoB, "UPDATE notificaciones_casilla SET primera_lectura_en = now() WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        Assert.Equal(0, await EjecutarAsync(comoB, "DELETE FROM notificaciones_casilla WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM notificaciones_casilla WHERE institucion_id = '{_escenario.InstitucionA}' AND primera_lectura_en IS NULL"));
    }

    [Fact]
    public async Task IgnoreQueryFilters_no_trae_notificaciones_de_otra_institucion_porque_RLS_las_oculta()
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionB);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();

        var notificaciones = await db.Set<NotificacionDeCasilla>().IgnoreQueryFilters().ToListAsync(Ct);

        Assert.Equal(_escenario.InstitucionB, Assert.Single(notificaciones).InstitucionId);
    }

    [Fact]
    public async Task Una_notificacion_no_puede_apuntar_a_la_casilla_el_expediente_o_la_observacion_de_otra_institucion()
    {
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => CopiarDeAAsync(propietario,
            "jsonb_build_object('id', gen_random_uuid(), 'institucion_id', @b, 'observacion_id', NULL, 'tipo', 'aviso')"));

        Assert.Equal("23503", error.SqlState); // violación de clave foránea
    }

    [Fact]
    public async Task La_observacion_va_si_y_solo_si_el_tipo_es_observacion_y_una_sola_vez()
    {
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();

        var avisoConObservacion = await Assert.ThrowsAsync<PostgresException>(() => CopiarDeAAsync(propietario,
            "jsonb_build_object('id', gen_random_uuid(), 'tipo', 'aviso', 'observacion_id', gen_random_uuid())"));
        var observacionSinObservacion = await Assert.ThrowsAsync<PostgresException>(() => CopiarDeAAsync(propietario,
            "jsonb_build_object('id', gen_random_uuid(), 'observacion_id', NULL)"));
        var dosVeces = await Assert.ThrowsAsync<PostgresException>(() => CopiarDeAAsync(propietario,
            "jsonb_build_object('id', gen_random_uuid())"));

        Assert.Equal("23514", avisoConObservacion.SqlState); // violación de CHECK
        Assert.Equal("23514", observacionSinObservacion.SqlState);
        Assert.Equal("23505", dosVeces.SqlState); // una notificación por observación
    }

    // ---------- lo que deposita la observación y lo que leen los repositorios ----------

    [Fact]
    public async Task Observar_deposita_la_notificacion_en_la_casilla_de_la_administrada_con_su_constancia()
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();

        var notificacion = await db.Set<NotificacionDeCasilla>().SingleAsync(Ct);
        var casilla = await db.Set<Casilla>().SingleAsync(c => c.UsuarioId == _a.Administrada.Id, Ct);
        Assert.Equal(casilla.Id, notificacion.CasillaId);
        Assert.Equal(_observadoDeA, notificacion.ExpedienteId);
        Assert.Equal(TipoDeNotificacion.Observacion, notificacion.Tipo);
        Assert.Equal(SurteEfecto, notificacion.SurteEfectoEn);
        Assert.Equal(EstadoDeAviso.Pendiente, notificacion.AvisoCorreo);
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM constancias WHERE tipo = 'notificacion' AND referencia_id = '{notificacion.Id}'"));
    }

    [Fact]
    public async Task El_seguimiento_y_la_constancia_de_notificacion_leen_cuando_surte_efecto()
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var expedientes = ambito.ServiceProvider.GetRequiredService<IRepositorioDeExpedientes>();
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var notificacion = await db.Set<NotificacionDeCasilla>().AsNoTracking().SingleAsync(Ct);

        Assert.Equal(SurteEfecto, await expedientes.SurteEfectoDeLaObservacionAsync(notificacion.ObservacionId!.Value, Ct));
        Assert.Equal(SurteEfecto, (await expedientes.NotificacionesAsync([notificacion.Id], Ct))[notificacion.Id].SurteEfectoEn);
    }

    [Fact]
    public async Task La_casilla_del_titular_lista_su_notificacion_cuenta_las_sin_leer_y_guarda_la_lectura()
    {
        var notificacionId = Guid.Empty;
        await using (var ambito = _escenario.Ambito(_escenario.InstitucionA))
        {
            var repositorio = ambito.ServiceProvider.GetRequiredService<IRepositorioDeNotificaciones>();
            var lista = await repositorio.DelTitularAsync(_a.Administrada.Id, null, 0, 20, Ct);
            var encontrada = Assert.Single(lista);
            Assert.Equal(await NumeroAsync(_observadoDeA), encontrada.NumeroExpediente);
            Assert.NotNull(encontrada.ConstanciaId);
            Assert.Equal(1, await repositorio.SinLeerAsync(_a.Administrada.Id, Ct));
            Assert.Empty(await repositorio.DelTitularAsync(_a.Mesa.Id, null, 0, 20, Ct));
            Assert.Empty(await repositorio.DelTitularAsync(_a.Administrada.Id, TipoDeNotificacion.Respuesta, 0, 20, Ct));
            Assert.Null(await repositorio.DelTitularAsync(_a.Mesa.Id, encontrada.Notificacion.Id, Ct));
            Assert.Equal(1, (await ambito.ServiceProvider.GetRequiredService<IContadoresDeCasilla>().DelTitularAsync(_a.Administrada.Id, Ct)).Notificaciones);

            var abierta = await repositorio.DelTitularAsync(_a.Administrada.Id, encontrada.Notificacion.Id, Ct);
            Assert.True(abierta!.Notificacion.RegistrarLectura(_escenario.Reloj.AhoraUtc));
            await repositorio.GuardarCambiosAsync(Ct);
            notificacionId = encontrada.Notificacion.Id;
        }

        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM notificaciones_casilla WHERE id = '{notificacionId}' AND primera_lectura_en IS NOT NULL"));
    }

    // ---------- ayudantes ----------

    /// <summary>Número visible del expediente, leído de la base.</summary>
    private async Task<string> NumeroAsync(Guid expedienteId)
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        return (await db.Set<Domain.Expedientes.Expediente>().AsNoTracking().SingleAsync(e => e.Id == expedienteId, Ct)).NumeroVisible;
    }

    /// <summary>Inserta una copia de la notificación de A con los cambios indicados (un <c>jsonb</c> que se mezcla con la fila).</summary>
    private Task<int> CopiarDeAAsync(NpgsqlConnection propietario, string cambios)
        => EjecutarAsync(
            propietario,
            "INSERT INTO notificaciones_casilla SELECT * FROM jsonb_populate_record(NULL::notificaciones_casilla, " +
            $"(SELECT to_jsonb(n) || {cambios} FROM notificaciones_casilla n WHERE n.institucion_id = @a))",
            ("a", _escenario.InstitucionA), ("b", _escenario.InstitucionB));

    private static async Task<long> EscalarAsync(NpgsqlConnection conexion, string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var comando = Crear(conexion, sql, parametros);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(Ct), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<int> EjecutarAsync(NpgsqlConnection conexion, string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var comando = Crear(conexion, sql, parametros);
        return await comando.ExecuteNonQueryAsync(Ct);
    }

    internal static NpgsqlCommand Crear(NpgsqlConnection conexion, string sql, (string Nombre, object Valor)[] parametros)
    {
        var comando = new NpgsqlCommand(sql, conexion);
        foreach (var (nombre, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nombre, valor);
        }

        return comando;
    }
}

/// <summary>
/// T443 (enmienda 23; FR-305 a FR-307, RNF-18): las notificaciones de respuesta y los mensajes de sus avisos con datos de dos
/// instituciones, como en T407. En cada institución un expediente llega a resuelto por la API y mesa de partes lo notifica: A lo
/// aprueba y B lo deniega. La clase es propia para no cambiar los conteos de la observación de <see cref="NotificacionesAislamientoTests"/>.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class NotificacionesDeRespuestaAislamientoTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private EscenarioDeInvitaciones _escenario = null!;
    private SiembraDeGestion _a = null!;
    private SiembraDeGestion _b = null!;
    private Guid _notificadoDeA;
    private Guid _notificadoDeB;
    private Guid _resueltoDeA;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, c =>
        {
            EscenarioDeInvitaciones.SubirLimites(c);
            c["Documentos:Almacen"] = "Memoria";
            c["Mensajeria:CanalSms"] = "Encendido"; // enmienda 30: las notificaciones de esta prueba tienen SMS
        });
        _a = await SiembraDeGestion.CrearAsync(_escenario, _escenario.InstitucionA, "70");
        _b = await SiembraDeGestion.CrearAsync(_escenario, _escenario.InstitucionB, "80");
        var directorDeA = await DirectorAsync(_escenario.InstitucionA, "70");
        var directorDeB = await DirectorAsync(_escenario.InstitucionB, "80");

        _notificadoDeA = await NotificadoAsync(_a, directorDeA, "aprobado", null);
        _notificadoDeB = await NotificadoAsync(_b, directorDeB, "denegado", "Las notas no están regularizadas.");
        _resueltoDeA = await _a.PresentarAsync();
        await _a.ResueltoAsync(_resueltoDeA, directorDeA);
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    // ---------- las tablas ----------

    [Fact]
    public async Task Con_la_variable_de_una_institucion_el_SQL_directo_solo_ve_sus_respuestas_y_sus_avisos()
    {
        await using var comoB = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionB);

        Assert.Equal(1, await EscalarAsync(comoB, "SELECT count(*) FROM notificaciones_casilla WHERE tipo = 'respuesta'"));
        Assert.Equal(0, await EscalarAsync(comoB, "SELECT count(*) FROM notificaciones_casilla WHERE expediente_id = @a", ("a", _notificadoDeA)));
        Assert.Equal(2, await EscalarAsync(comoB, "SELECT count(*) FROM mensajes_salientes WHERE plantilla = 'respuesta_notificada'"));
        Assert.Equal(0, await EscalarAsync(comoB,
            "SELECT count(*) FROM mensajes_salientes WHERE plantilla = 'respuesta_notificada' AND institucion_id = @a", ("a", _escenario.InstitucionA)));
    }

    [Fact]
    public async Task Sin_variable_o_con_contexto_de_plataforma_la_aplicacion_no_ve_respuestas_ni_sus_avisos()
    {
        await using var sinContexto = await _escenario.AbrirComoAplicacionSinContextoAsync();
        await using var plataforma = await _escenario.AbrirComoAplicacionAsync("plataforma", null);

        foreach (var conexion in new[] { sinContexto, plataforma })
        {
            Assert.Equal(0, await EscalarAsync(conexion, "SELECT count(*) FROM notificaciones_casilla WHERE tipo = 'respuesta'"));
            Assert.Equal(0, await EscalarAsync(conexion, "SELECT count(*) FROM mensajes_salientes WHERE plantilla = 'respuesta_notificada'"));
        }
    }

    [Fact]
    public async Task IgnoreQueryFilters_no_trae_respuestas_de_otra_institucion_porque_RLS_las_oculta()
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionB);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();

        var respuestas = await db.Set<NotificacionDeCasilla>().IgnoreQueryFilters()
            .Where(n => n.Tipo == TipoDeNotificacion.Respuesta).ToListAsync(Ct);

        var respuesta = Assert.Single(respuestas);
        Assert.Equal(_notificadoDeB, respuesta.ExpedienteId);
        Assert.NotNull(respuesta.MensajeCorreoId);
        Assert.NotNull(respuesta.MensajeSmsId);
    }

    [Fact]
    public async Task Los_avisos_y_el_documento_de_una_respuesta_no_pueden_ser_de_otra_institucion_ni_de_otro_expediente()
    {
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();

        var correoDeB = await Assert.ThrowsAsync<PostgresException>(() => CambiarRespuestaDeAAsync(propietario,
            "mensaje_correo_id = (SELECT mensaje_correo_id FROM notificaciones_casilla WHERE institucion_id = @b AND tipo = 'respuesta')"));
        var smsDeB = await Assert.ThrowsAsync<PostgresException>(() => CambiarRespuestaDeAAsync(propietario,
            "mensaje_sms_id = (SELECT mensaje_sms_id FROM notificaciones_casilla WHERE institucion_id = @b AND tipo = 'respuesta')"));
        var documentoDeB = await Assert.ThrowsAsync<PostgresException>(() => CambiarRespuestaDeAAsync(propietario,
            "adjunto_id = (SELECT adjunto_id FROM notificaciones_casilla WHERE institucion_id = @b AND tipo = 'respuesta')"));
        var documentoDeOtroExpediente = await Assert.ThrowsAsync<PostgresException>(() => CambiarRespuestaDeAAsync(propietario,
            "adjunto_id = (SELECT id FROM adjuntos WHERE expediente_id = @resuelto AND rol = 'respuesta')"));

        Assert.All([correoDeB, smsDeB, documentoDeB, documentoDeOtroExpediente], e => Assert.Equal("23503", e.SqlState)); // clave foránea
    }

    [Fact]
    public async Task El_documento_va_si_y_solo_si_el_tipo_es_respuesta()
    {
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();

        var respuestaSinDocumento = await Assert.ThrowsAsync<PostgresException>(() => CambiarRespuestaDeAAsync(propietario, "adjunto_id = NULL"));
        var avisoConDocumento = await Assert.ThrowsAsync<PostgresException>(() => CambiarRespuestaDeAAsync(propietario, "tipo = 'aviso'"));

        Assert.Equal("23514", respuestaSinDocumento.SqlState); // violación de CHECK
        Assert.Equal("23514", avisoConDocumento.SqlState);
    }

    [Fact]
    public async Task Modificar_o_borrar_respuestas_de_otra_institucion_no_afecta_a_ninguna()
    {
        await using var comoB = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionB);

        Assert.Equal(0, await EjecutarAsync(comoB, "UPDATE notificaciones_casilla SET mensaje_sms_id = NULL WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        Assert.Equal(0, await EjecutarAsync(comoB, "DELETE FROM notificaciones_casilla WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM notificaciones_casilla WHERE expediente_id = '{_notificadoDeA}' AND mensaje_sms_id IS NOT NULL"));
    }

    // ---------- lo que leen los repositorios ----------

    [Fact]
    public async Task Los_repositorios_leen_la_respuesta_notificada_de_la_institucion_activa_y_no_la_de_otra()
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var gestion = ambito.ServiceProvider.GetRequiredService<IRepositorioDeGestion>();
        var expedientes = ambito.ServiceProvider.GetRequiredService<IRepositorioDeExpedientes>();

        var deA = await gestion.NotificacionDeRespuestaAsync(_notificadoDeA, Ct);

        Assert.NotNull(deA);
        Assert.Equal(_notificadoDeA, deA.Notificacion.ExpedienteId);
        Assert.Equal(deA.Notificacion.Id, deA.Constancia.ReferenciaId);
        Assert.Equal(new EstadoDeMensaje("pendiente", 0), deA.Correo);
        Assert.Equal(new EstadoDeMensaje("pendiente", 0), deA.Sms);
        Assert.Equal(deA.Notificacion.AdjuntoId, await expedientes.DocumentoNotificadoAsync(_notificadoDeA, Ct));
        Assert.Null(await gestion.NotificacionDeRespuestaAsync(_resueltoDeA, Ct));
        Assert.Null(await expedientes.DocumentoNotificadoAsync(_resueltoDeA, Ct));
        Assert.Null(await gestion.NotificacionDeRespuestaAsync(_notificadoDeB, Ct));
        Assert.Null(await expedientes.DocumentoNotificadoAsync(_notificadoDeB, Ct));
    }

    [Fact]
    public async Task La_casilla_de_cada_titular_trae_su_respuesta_con_la_decision_firmada_y_sus_avisos()
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionB);
        var repositorio = ambito.ServiceProvider.GetRequiredService<IRepositorioDeNotificaciones>();

        var deB = Assert.Single(await repositorio.DelTitularAsync(_b.Administrada.Id, TipoDeNotificacion.Respuesta, 0, 20, Ct));

        Assert.Equal(_notificadoDeB, deB.Notificacion.ExpedienteId);
        Assert.NotNull(deB.ConstanciaId);
        Assert.Equal("denegado", deB.Respuesta!.Resultado);
        Assert.Equal("Las notas no están regularizadas.", deB.Respuesta.Motivo);
        Assert.Equal(deB.Notificacion.AdjuntoId, deB.Respuesta.Documento.Id);
        Assert.Equal("pendiente", deB.Correo!.Estado);
        Assert.Equal("pendiente", deB.Sms!.Estado);
        Assert.Empty(await repositorio.DelTitularAsync(_a.Administrada.Id, TipoDeNotificacion.Respuesta, 0, 20, Ct));
    }

    // ---------- ayudantes ----------

    private async Task<string> DirectorAsync(Guid institucion, string prefijo)
    {
        var director = await _escenario.CrearCuentaAsync($"{prefijo}000004", $"director{prefijo}@ejemplo.pe", conSegundoFactor: true,
            rolDePersonal: Roles.Director, institucion: institucion);
        return await _escenario.SesionActivaAsync(director);
    }

    private static async Task<Guid> NotificadoAsync(SiembraDeGestion siembra, string cookieDeDirector, string resultado, string? motivo)
    {
        var expediente = await siembra.PresentarAsync();
        var version = await siembra.ResueltoAsync(expediente, cookieDeDirector, resultado: resultado, motivo: motivo);
        var notificado = await siembra.AccionAsync(expediente, "notificar", new { versionEsperada = version });
        Assert.Equal(System.Net.HttpStatusCode.OK, notificado.StatusCode);
        return expediente;
    }

    /// <summary>Cambia con SQL directo la notificación de respuesta de A (como propietario, sin RLS).</summary>
    private Task<int> CambiarRespuestaDeAAsync(NpgsqlConnection propietario, string asignacion)
        => EjecutarAsync(
            propietario,
            $"UPDATE notificaciones_casilla SET {asignacion} WHERE expediente_id = @notificado AND tipo = 'respuesta'",
            ("notificado", _notificadoDeA), ("b", _escenario.InstitucionB), ("resuelto", _resueltoDeA));

    private static async Task<long> EscalarAsync(NpgsqlConnection conexion, string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var comando = NotificacionesAislamientoTests.Crear(conexion, sql, parametros);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(Ct), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<int> EjecutarAsync(NpgsqlConnection conexion, string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var comando = NotificacionesAislamientoTests.Crear(conexion, sql, parametros);
        return await comando.ExecuteNonQueryAsync(Ct);
    }
}
