using MesaPartes.Application.Notificaciones;
using MesaPartes.Application.Tests.Presentacion;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Notificaciones;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Tests.Notificaciones;

/// <summary>
/// T406 (enmienda 20, FR-249, FR-294, PA-12): el titular lista las notificaciones de su casilla y abre una. La primera lectura es
/// el acuse de recibo automático: se guarda y se audita una sola vez. La notificación de otra cuenta no existe para quien consulta.
/// Septiembre de 2026, lunes a viernes de 8:00 a 17:00 en Lima.
/// </summary>
public sealed class NotificacionesTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2026, 9, 10, 15, 0, 0, TimeSpan.Zero);

    private static readonly HorarioDeAtencion Horario =
        HorarioDeAtencion.Crear([.. Enumerable.Range(1, 5).Select(d => new TramoDeAtencion(d, new TimeOnly(8, 0), new TimeOnly(17, 0)))]).Valor;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly RepositorioDeNotificacionesFalso _repositorio = new();
    private readonly AuditoriaDePresentacionFalsa _auditoria = new();
    private readonly RelojDePresentacion _reloj = new(Ahora);
    private readonly ServicioDeNotificaciones _notificaciones;
    private readonly Guid _titular = Guid.NewGuid();
    private readonly Guid _otraCuenta = Guid.NewGuid();

    public NotificacionesTests() => _notificaciones = new ServicioDeNotificaciones(_repositorio, _auditoria, _reloj, new CalendarioFalso());

    /// <summary>Deposita la observación del expediente 2026-<paramref name="numero"/> en la casilla del titular indicado.</summary>
    private NotificacionDeCasilla Depositar(Guid titular, int numero, DateTimeOffset depositadaEn)
    {
        var expediente = Guid.NewGuid();
        var notificacion = NotificacionDeCasilla.DeObservacion(
            Institucion, expediente, Guid.NewGuid(), Guid.NewGuid(), NumeroDeExpediente.Crear(2026, numero), depositadaEn, Horario,
            new HashSet<DateOnly>()).Valor;
        _repositorio.Notificaciones.Add((titular, new NotificacionEnCasilla(notificacion, NumeroDeExpediente.Crear(2026, numero).ToString(), Guid.NewGuid())));
        return notificacion;
    }

    [Fact]
    public async Task El_titular_lista_sus_notificaciones_de_la_mas_reciente_a_la_mas_antigua_con_las_sin_leer()
    {
        var antigua = Depositar(_titular, 1, new DateTimeOffset(2026, 9, 2, 15, 0, 0, TimeSpan.Zero));
        var reciente = Depositar(_titular, 2, new DateTimeOffset(2026, 9, 4, 23, 0, 0, TimeSpan.Zero)); // viernes a las 18:00
        antigua.RegistrarLectura(Ahora);
        Depositar(_otraCuenta, 3, Ahora);

        var pagina = await _notificaciones.ListarAsync(_titular, null, 1, Ct);

        Assert.Equal([reciente.Id, antigua.Id], pagina.Notificaciones.Select(n => n.Id));
        Assert.Equal(1, pagina.SinLeer);
        var vista = pagina.Notificaciones[0];
        Assert.Equal(TipoDeNotificacion.Observacion, vista.Tipo);
        Assert.Equal("Observación del expediente 2026-000002", vista.Titulo);
        Assert.Equal("2026-000002", vista.NumeroExpediente);
        Assert.Equal(reciente.ExpedienteId, vista.ExpedienteId);
        Assert.NotNull(vista.ConstanciaId);
        Assert.Equal(reciente.DepositadaEn, vista.DepositadaEn);
        Assert.Equal(new DateTimeOffset(2026, 9, 7, 13, 0, 0, TimeSpan.Zero), vista.SurteEfectoEn); // lunes a las 8:00
        Assert.Null(vista.PrimeraLecturaEn);
        Assert.Null(vista.PlazoConfirmacionHasta);
        Assert.Equal(Ahora, pagina.Notificaciones[1].PrimeraLecturaEn);
    }

    [Fact]
    public async Task La_lista_pide_la_pagina_de_20_y_el_tipo_indicado()
    {
        await _notificaciones.ListarAsync(_titular, TipoDeNotificacion.Observacion, 2, Ct);

        Assert.Equal((TipoDeNotificacion.Observacion, 20, 20), _repositorio.UltimaConsulta);
    }

    [Fact]
    public async Task Abrir_registra_la_primera_lectura_y_la_audita_una_sola_vez()
    {
        var notificacion = Depositar(_titular, 1, new DateTimeOffset(2026, 9, 2, 15, 0, 0, TimeSpan.Zero));

        var primera = await _notificaciones.AbrirAsync(_titular, notificacion.Id, Ct);
        _reloj.AhoraUtc = Ahora.AddHours(3);
        var segunda = await _notificaciones.AbrirAsync(_titular, notificacion.Id, Ct);

        Assert.True(primera.EsExito);
        Assert.Equal(Ahora, primera.Valor.PrimeraLecturaEn);
        Assert.Equal(Ahora, segunda.Valor.PrimeraLecturaEn);
        Assert.Equal(Ahora, notificacion.PrimeraLecturaEn);
        var leida = Assert.Single(_auditoria.Eventos);
        Assert.Equal(CatalogoDeAcciones.NotificacionLeida, leida.Accion);
        Assert.Equal(_titular, leida.ActorUsuarioId);
        Assert.Equal(Roles.Administrado, leida.ActorRol);
        Assert.Equal("notificacion", leida.EntidadTipo);
        Assert.Equal(notificacion.Id, leida.EntidadId);
        Assert.Equal(1, _repositorio.Guardados);
    }

    [Fact]
    public async Task La_notificacion_de_otra_cuenta_responde_no_encontrado_y_no_registra_la_lectura()
    {
        var ajena = Depositar(_otraCuenta, 1, new DateTimeOffset(2026, 9, 2, 15, 0, 0, TimeSpan.Zero));

        var resultado = await _notificaciones.AbrirAsync(_titular, ajena.Id, Ct);

        Assert.Equal("no_encontrado", resultado.Error!.Codigo);
        Assert.Null(ajena.PrimeraLecturaEn);
        Assert.Empty(_auditoria.Eventos);
    }

    // T441 (enmienda 23, FR-248, FR-251, FR-305, FR-306): la respuesta del expediente en la casilla.

    private static readonly byte[] Certificado = "%PDF-1.7\ncertificado de estudios\n%%EOF"u8.ToArray();

    /// <summary>
    /// Deposita la respuesta del expediente 2026-000007 el viernes 04/09 a las 18:40 (surte efecto el lunes 07/09 a las 8:00 y el
    /// plazo para confirmar vence el lunes 14/09 a las 17:00), con el documento firmado y los mensajes de sus avisos.
    /// </summary>
    private NotificacionDeCasilla DepositarRespuesta(
        Guid titular, string resultado, string? motivo, EstadoDeMensaje? correo, EstadoDeMensaje? sms)
    {
        var expediente = Guid.NewGuid();
        var documento = Domain.Documentos.Adjunto.DeRespuesta(
            Institucion, expediente, "Certificado_2026-000007.pdf", Domain.Documentos.ReglasDeDocumentos.Validar(Certificado).Valor,
            new DateTimeOffset(2026, 9, 3, 15, 0, 0, TimeSpan.Zero));
        var notificacion = NotificacionDeCasilla.DeRespuesta(
            Institucion, expediente, Guid.NewGuid(), documento.Id, NumeroDeExpediente.Crear(2026, 7),
            new DateTimeOffset(2026, 9, 4, 23, 40, 0, TimeSpan.Zero), Horario, new HashSet<DateOnly>()).Valor;
        _repositorio.Notificaciones.Add((titular, new NotificacionEnCasilla(
            notificacion, "2026-000007", Guid.NewGuid(), new RespuestaEnCasilla(resultado, motivo, documento), correo, sms,
            TramiteNombre: "Certificado de estudios")));
        return notificacion;
    }

    [Fact]
    public async Task La_respuesta_aprobada_trae_el_resultado_el_documento_el_plazo_para_confirmar_y_los_dias_habiles_que_quedan()
    {
        var notificacion = DepositarRespuesta(_titular, "aprobado", null, new EstadoDeMensaje("enviado", 1), new EstadoDeMensaje("pendiente", 0));

        var vista = Assert.Single((await _notificaciones.ListarAsync(_titular, null, 1, Ct)).Notificaciones);

        Assert.Equal(TipoDeNotificacion.Respuesta, vista.Tipo);
        Assert.Equal("Respuesta del expediente 2026-000007", vista.Titulo);
        Assert.Equal("aprobado", vista.Resultado);
        Assert.Null(vista.MotivoDenegacion);
        var adjunto = Assert.IsType<Application.Presentacion.AdjuntoVista>(vista.Adjunto);
        Assert.Equal(notificacion.AdjuntoId, adjunto.Id);
        Assert.Equal("Certificado_2026-000007.pdf", adjunto.Nombre);
        Assert.Equal("respuesta", adjunto.Rol);
        Assert.Equal(new DateTimeOffset(2026, 9, 7, 13, 0, 0, TimeSpan.Zero), vista.SurteEfectoEn);
        Assert.Equal(new DateTimeOffset(2026, 9, 14, 22, 0, 0, TimeSpan.Zero), vista.PlazoConfirmacionHasta);
        Assert.Equal(2, vista.DiasHabilesRestantes); // jueves 10/09: quedan el viernes 11 y el lunes 14
        Assert.Equal("enviado", vista.AvisoCorreo);
        Assert.Equal("pendiente", vista.AvisoSms);
    }

    [Fact]
    public async Task La_respuesta_trae_el_nombre_del_tramite_y_el_del_documento_para_la_tarjeta()
    {
        DepositarRespuesta(_titular, "aprobado", null, null, null);

        var vista = Assert.Single((await _notificaciones.ListarAsync(_titular, null, 1, Ct)).Notificaciones);

        Assert.Equal("Certificado de estudios", vista.TramiteNombre);
        Assert.Equal("Certificado_2026-000007.pdf", vista.DocumentoNombre);
    }

    [Fact]
    public async Task La_observacion_trae_el_nombre_del_tramite_y_no_trae_nombre_de_documento()
    {
        var observacion = NotificacionDeCasilla.DeObservacion(
            Institucion, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), NumeroDeExpediente.Crear(2026, 8), Ahora, Horario,
            new HashSet<DateOnly>()).Valor;
        _repositorio.Notificaciones.Add((_titular, new NotificacionEnCasilla(
            observacion, "2026-000008", null, TramiteNombre: "Constancia de matrícula")));

        var vista = Assert.Single((await _notificaciones.ListarAsync(_titular, null, 1, Ct)).Notificaciones);

        Assert.Equal("Constancia de matrícula", vista.TramiteNombre);
        Assert.Null(vista.DocumentoNombre);
    }

    [Fact]
    public async Task La_respuesta_denegada_trae_el_motivo_y_un_aviso_con_un_intento_fallido_figura_fallido()
    {
        var notificacion = DepositarRespuesta(
            _titular, "denegado", "Las notas de 5.º de primaria no están regularizadas.", new EstadoDeMensaje("pendiente", 2), null);

        var vista = (await _notificaciones.AbrirAsync(_titular, notificacion.Id, Ct)).Valor;

        Assert.Equal("denegado", vista.Resultado);
        Assert.Equal("Las notas de 5.º de primaria no están regularizadas.", vista.MotivoDenegacion);
        Assert.Equal("fallido", vista.AvisoCorreo);
        Assert.Null(vista.AvisoSms);
        Assert.Equal(Ahora, vista.PrimeraLecturaEn);
    }

    [Fact]
    public async Task La_lectura_de_la_respuesta_es_idempotente_y_no_cambia_el_plazo_para_confirmar()
    {
        var notificacion = DepositarRespuesta(_titular, "aprobado", null, null, null);
        var plazo = notificacion.PlazoConfirmacionHasta;

        await _notificaciones.AbrirAsync(_titular, notificacion.Id, Ct);
        _reloj.AhoraUtc = Ahora.AddDays(1);
        var segunda = (await _notificaciones.AbrirAsync(_titular, notificacion.Id, Ct)).Valor;

        Assert.Equal(Ahora, segunda.PrimeraLecturaEn);
        Assert.Equal(plazo, segunda.PlazoConfirmacionHasta);
        Assert.Single(_auditoria.Eventos);
    }

    [Fact]
    public async Task La_respuesta_de_otro_titular_responde_no_encontrado()
    {
        var ajena = DepositarRespuesta(_otraCuenta, "aprobado", null, null, null);

        var resultado = await _notificaciones.AbrirAsync(_titular, ajena.Id, Ct);

        Assert.Equal("no_encontrado", resultado.Error!.Codigo);
        Assert.Null(ajena.PrimeraLecturaEn);
    }

    [Fact]
    public async Task La_observacion_no_trae_resultado_ni_dias_para_confirmar_y_trae_el_estado_de_sus_avisos()
    {
        var expediente = Guid.NewGuid();
        var observacion = NotificacionDeCasilla.DeObservacion(
            Institucion, expediente, Guid.NewGuid(), Guid.NewGuid(), NumeroDeExpediente.Crear(2026, 8), Ahora, Horario, new HashSet<DateOnly>()).Valor;
        _repositorio.Notificaciones.Add((_titular, new NotificacionEnCasilla(
            observacion, "2026-000008", Guid.NewGuid(), null, new EstadoDeMensaje("enviado", 1), null)));

        var vista = Assert.Single((await _notificaciones.ListarAsync(_titular, null, 1, Ct)).Notificaciones);

        Assert.Null(vista.Resultado);
        Assert.Null(vista.MotivoDenegacion);
        Assert.Null(vista.Adjunto);
        Assert.Null(vista.DiasHabilesRestantes);
        Assert.Equal("enviado", vista.AvisoCorreo);
        Assert.Null(vista.AvisoSms);
    }
}
