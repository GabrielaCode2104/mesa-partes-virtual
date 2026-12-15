using System.Text;
using MesaPartes.Application.Gestion;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Notificaciones;
using MesaPartes.Application.Puertos;
using MesaPartes.Application.Tests.Presentacion;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Firmas;
using MesaPartes.Domain.Notificaciones;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Gestion;

/// <summary>
/// T441 (enmienda 23, FR-244, FR-248 a FR-252, FR-303 a FR-307): notificar la respuesta firmada. Notifica mesa de partes o el
/// responsable del área actual, nunca sobre su propio expediente; antes se recalcula la huella del documento guardado y, si cambió,
/// no se notifica. La notificación, su constancia, los avisos y las auditorías van en un solo guardado y los avisos se publican
/// después. La vista trae la notificación prevista y, ya notificado, el estado de los avisos. Las bandejas por notificar y
/// notificados, y archivar el notificado.
/// </summary>
/// <remarks>
/// Septiembre de 2026 sin feriados, de lunes a viernes de 8:00 a 17:00 en Lima. Todo ocurre el miércoles 02/09 a las 10:00, salvo
/// lo que se notifica fuera del horario.
/// </remarks>
public sealed class NotificarTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid AreaMesa = Guid.NewGuid();
    private static readonly Guid AreaSecretaria = Guid.NewGuid();
    private static readonly Guid AreaDireccion = Guid.NewGuid();
    private static readonly Guid AreaTesoreria = Guid.NewGuid();
    private static readonly DateTimeOffset Presentado = new(2026, 9, 1, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ahora = new(2026, 9, 2, 15, 0, 0, TimeSpan.Zero); // miércoles 10:00 en Lima

    private static readonly byte[] Certificado = Encoding.ASCII.GetBytes("%PDF-1.7\ncertificado de estudios\n%%EOF");

    private const string MotivoDeLaDenegacion = "Las notas de 5.º de primaria no están regularizadas.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Instante en UTC de una hora de pared de Lima de septiembre de 2026.</summary>
    private static DateTimeOffset Lima(int dia, int hora, int minuto = 0) => new(2026, 9, dia, hora + 5, minuto, 0, TimeSpan.Zero);

    private readonly RepositorioDeGestionFalso _repositorio = new();
    private readonly AlmacenDeDocumentosFalso _almacen = new();
    private readonly AuditoriaDePresentacionFalsa _auditoria = new();
    private readonly BandejaFalsa _bandeja = new();
    private readonly GeneradorDeEntregableFalso _entregables = new();
    private readonly RelojDePresentacion _reloj = new(Ahora);
    private readonly ServicioDeGestion _gestion;
    private readonly ActorDeGestion _mesa = new(Guid.NewGuid(), Roles.MesaDePartes, AreaMesa, "idx-mesa");
    private readonly ActorDeGestion _responsable = new(Guid.NewGuid(), Roles.ResponsableDeArea, AreaSecretaria, "idx-responsable");
    private readonly ActorDeGestion _responsableDeTesoreria = new(Guid.NewGuid(), Roles.ResponsableDeArea, AreaTesoreria, "idx-tesoreria");
    private readonly ActorDeGestion _director = new(Guid.NewGuid(), Roles.Director, AreaDireccion, "idx-director");
    private readonly ActorDeGestion _directorDeSecretaria = new(Guid.NewGuid(), Roles.Director, AreaSecretaria, "idx-director-secretaria");
    private readonly Guid _casilla = Guid.NewGuid();
    private readonly Expediente _expediente;

    public NotificarTests()
    {
        _gestion = Gestion(OpcionesDeMensajeria.Encendido);
        foreach (var actor in new[] { _mesa, _responsable, _responsableDeTesoreria, _director, _directorDeSecretaria })
        {
            _repositorio.Agregar(actor);
        }

        var tramite = Tramite.Crear(Institucion, "Certificado de estudios", "Certificado.", Dinero.Crear(0m).Valor, 10, AreaMesa,
            [new NuevoRequisito("Solicitud dirigida al director", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre)],
            [
                new NuevoPaso(AreaMesa, AccionDePaso.RevisarRequisitos),
                // T489: el documento resultado lo sube el área del paso «Aprobar y firmar»; en este escenario es la de quien atiende.
                new NuevoPaso(AreaSecretaria, AccionDePaso.AprobarFirmar),
                new NuevoPaso(AreaDireccion, AccionDePaso.RevisarVistoBueno),
                new NuevoPaso(AreaSecretaria, AccionDePaso.Notificar),
            ]).Valor;
        var horario = HorarioDeAtencion.Crear([.. Enumerable.Range(1, 5).Select(d => new TramoDeAtencion(d, new TimeOnly(8, 0), new TimeOnly(17, 0)))]).Valor;
        _expediente = Expediente.Presentar(Institucion, NumeroDeExpediente.Crear(2026, 123), TramiteCongelado.Desde(tramite), Guid.NewGuid(),
            Guid.NewGuid(), Presentado, horario, new HashSet<DateOnly>()).Valor.Expediente;
        Solicitante("maria@ejemplo.pe", "987654321");
    }

    private void Solicitante(string? correo, string? celular)
        => _repositorio.Agregar(new ExpedienteParaGestion(
            _expediente, "idx-solicitante", "idx-beneficiario", RelacionConElBeneficiario.Propio, correo, _casilla, celular));

    /// <summary>Deriva a Secretaría, la responsable toma, adjunta la respuesta y la envía, y el director decide y firma.</summary>
    private async Task ResueltoAsync(string resultado = ResultadoDeFirma.Aprobado, string? motivo = null)
    {
        var solicitud = _expediente.TramiteCongelado.Requisitos[0].Id.ToString();
        Assert.True((await _gestion.VerificarYDerivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id,
            new EntradaVerificarYDerivar(_expediente.Version, [new FilaDeVerificacion(solicitud, true)], null, null, null, null), Ct)).EsExito);
        Assert.True((await _gestion.TomarAsync(_responsable.Id, _responsable.Rol, _expediente.Id, _expediente.Version, Ct)).EsExito);
        Assert.True((await _gestion.AdjuntarRespuestaAsync(
            _responsable.Id, _responsable.Rol, _expediente.Id, "Certificado_2026-000123.pdf", Certificado, _expediente.Version, Ct)).EsExito);
        Assert.True((await _gestion.EnviarAAprobacionAsync(_responsable.Id, _responsable.Rol, _expediente.Id, _expediente.Version, Ct)).EsExito);
        Assert.True((await _gestion.ResolverAsync(_director.Id, _director.Rol, _expediente.Id,
            new EntradaResolver(_expediente.Version, resultado, motivo), Ct)).EsExito);
    }

    private Task<Resultado<ExpedienteDeGestionVista>> NotificarAsync(ActorDeGestion? actor = null, int? version = null)
    {
        var quien = actor ?? _mesa;
        return _gestion.NotificarAsync(quien.Id, quien.Rol, _expediente.Id, version ?? _expediente.Version, Ct);
    }

    private Task<Resultado<ExpedienteDeGestionVista>> VistaAsync(ActorDeGestion actor)
        => _gestion.ObtenerAsync(actor.Id, actor.Rol, _expediente.Id, Ct);

    private Firma Firma() => Assert.Single(_repositorio.Firmas);

    private Adjunto Respuesta() => _repositorio.Adjuntos.Last(a => a.Rol == RolDeAdjunto.Respuesta);

    private List<string> Acciones() => [.. _auditoria.Eventos.Select(e => e.Accion)];

    private List<(CanalDeMensaje Canal, string Plantilla, string Destinatario, IReadOnlyDictionary<string, string> Parametros)> Avisos()
        => [.. _bandeja.Mensajes.Where(m => m.Plantilla == PlantillasDeGestion.RespuestaNotificada)];

    /// <summary>Nada de la notificación quedó: ni depósito, ni constancia, ni avisos, ni movimiento, ni cambio de estado o versión.</summary>
    private void SinNotificar(int version, int publicaciones = 0)
    {
        Assert.DoesNotContain(_repositorio.Notificaciones, n => n.Tipo == TipoDeNotificacion.Respuesta);
        Assert.DoesNotContain(_repositorio.Constancias, c => c.Tipo == TipoDeConstancia.Notificacion);
        Assert.DoesNotContain(_repositorio.Movimientos, m => m.Accion == AccionDeMovimiento.Notificado);
        Assert.Equal(EstadoDeExpediente.Resuelto, _expediente.Estado);
        Assert.Equal(version, _expediente.Version);
        Assert.DoesNotContain(CatalogoDeAcciones.ExpedienteNotificado, Acciones());
        Assert.DoesNotContain(CatalogoDeAcciones.NotificacionDepositada, Acciones());
        Assert.Equal(publicaciones, _bandeja.Publicaciones);
    }

    // Notificar

    [Fact]
    public async Task Mesa_de_partes_notifica_y_deposita_la_respuesta_con_su_constancia_avisos_y_auditorias_en_un_solo_guardado()
    {
        await ResueltoAsync();
        var guardados = _repositorio.Guardados;
        var publicaciones = _bandeja.Publicaciones;

        var notificado = await NotificarAsync();

        Assert.True(notificado.EsExito, notificado.Error?.Codigo);
        Assert.Equal(guardados + 1, _repositorio.Guardados);
        Assert.Equal(publicaciones + 1, _bandeja.Publicaciones);
        Assert.Equal(EstadoDeExpediente.Notificado, _expediente.Estado);
        Assert.Single(_repositorio.Movimientos, m => m.Accion == AccionDeMovimiento.Notificado);

        var notificacion = Assert.Single(_repositorio.Notificaciones, n => n.Tipo == TipoDeNotificacion.Respuesta);
        Assert.Equal(_casilla, notificacion.CasillaId);
        Assert.Equal(Firma().AdjuntoId, notificacion.AdjuntoId);
        Assert.Equal(Ahora, notificacion.DepositadaEn);
        Assert.Equal(Ahora, notificacion.SurteEfectoEn);
        Assert.Equal(Lima(9, 17), notificacion.PlazoConfirmacionHasta); // cinco días hábiles: 3, 4, 7, 8 y 9 de septiembre

        var constancia = Assert.Single(_repositorio.Constancias, c => c.Tipo == TipoDeConstancia.Notificacion);
        Assert.Equal(notificacion.Id, constancia.ReferenciaId);
        Assert.Equal(_expediente.Id, constancia.ExpedienteId);

        var avisos = Avisos();
        Assert.Equal(2, avisos.Count);
        Assert.Equal((CanalDeMensaje.Correo, "maria@ejemplo.pe"), (avisos[0].Canal, avisos[0].Destinatario));
        Assert.Equal((CanalDeMensaje.Sms, "987654321"), (avisos[1].Canal, avisos[1].Destinatario));
        Assert.Equal(_bandeja.Ids[_bandeja.Mensajes.IndexOf(avisos[0])], notificacion.MensajeCorreoId);
        Assert.Equal(_bandeja.Ids[_bandeja.Mensajes.IndexOf(avisos[1])], notificacion.MensajeSmsId);

        var acciones = Acciones();
        Assert.Contains(CatalogoDeAcciones.ExpedienteNotificado, acciones);
        Assert.Contains(CatalogoDeAcciones.NotificacionDepositada, acciones);
        Assert.Contains(CatalogoDeAcciones.ConstanciaEmitida, acciones);
        var depositada = Assert.Single(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.NotificacionDepositada);
        Assert.Equal(notificacion.Id, depositada.EntidadId);
        Assert.Equal(_mesa.Id, depositada.ActorUsuarioId);
    }

    [Fact]
    public async Task Los_avisos_llevan_el_numero_y_la_fecha_de_efecto_sin_el_resultado_el_motivo_ni_nombres()
    {
        await ResueltoAsync(ResultadoDeFirma.Denegado, MotivoDeLaDenegacion);

        await NotificarAsync();

        Assert.All(Avisos(), aviso =>
        {
            Assert.Equal(["numero", "surte_efecto"], aviso.Parametros.Keys.Order());
            Assert.Equal("2026-000123", aviso.Parametros["numero"]);
            Assert.Equal("02/09/2026 10:00 a. m.", aviso.Parametros["surte_efecto"]);
            Assert.DoesNotContain(aviso.Parametros.Values, v => v.Contains("deneg", StringComparison.OrdinalIgnoreCase)
                || v.Contains("aprob", StringComparison.OrdinalIgnoreCase) || v.Contains("notas", StringComparison.OrdinalIgnoreCase)
                || v.Contains("Rosa", StringComparison.Ordinal));
        });
    }

    /// <summary>El servicio con el canal SMS indicado (enmienda 30) y los mismos dobles de la prueba.</summary>
    private ServicioDeGestion Gestion(OpcionesDeMensajeria mensajeria)
        => new(_repositorio, _almacen, new CalendarioFalso(), _bandeja, _auditoria, new ContextoDePresentacionFalso(Institucion), _reloj,
            new GeneradorDeCodigosFalso(), mensajeria, _entregables);

    [Fact]
    public async Task Con_el_canal_SMS_apagado_la_respuesta_se_avisa_solo_por_correo_y_la_notificacion_queda_sin_SMS()
    {
        await ResueltoAsync();
        var apagado = Gestion(OpcionesDeMensajeria.Apagado);

        var resultado = await apagado.NotificarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, _expediente.Version, Ct);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        var aviso = Assert.Single(Avisos());
        Assert.Equal((CanalDeMensaje.Correo, "maria@ejemplo.pe"), (aviso.Canal, aviso.Destinatario));
        var notificacion = Assert.Single(_repositorio.Notificaciones, n => n.Tipo == TipoDeNotificacion.Respuesta);
        Assert.NotNull(notificacion.MensajeCorreoId);
        Assert.Null(notificacion.MensajeSmsId);
    }

    [Fact]
    public async Task Con_el_canal_SMS_apagado_la_notificacion_prevista_no_anuncia_un_SMS()
    {
        await ResueltoAsync();

        var prevista = (await Gestion(OpcionesDeMensajeria.Apagado).ObtenerAsync(_mesa.Id, _mesa.Rol, _expediente.Id, Ct))
            .Valor.NotificacionPrevista!;

        Assert.Equal("m•••••@ejemplo.pe", prevista.CorreoOculto);
        Assert.Null(prevista.CelularOculto);
    }

    [Fact]
    public async Task Sin_opciones_el_canal_SMS_esta_apagado()
    {
        await ResueltoAsync();
        var sinOpciones = new ServicioDeGestion(
            _repositorio, _almacen, new CalendarioFalso(), _bandeja, _auditoria, new ContextoDePresentacionFalso(Institucion), _reloj,
            new GeneradorDeCodigosFalso());

        await sinOpciones.NotificarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, _expediente.Version, Ct);

        Assert.Equal(CanalDeMensaje.Correo, Assert.Single(Avisos()).Canal);
    }

    [Fact]
    public async Task Sin_celular_solo_se_avisa_por_correo()
    {
        Solicitante("maria@ejemplo.pe", null);
        await ResueltoAsync();

        await NotificarAsync();

        var aviso = Assert.Single(Avisos());
        Assert.Equal(CanalDeMensaje.Correo, aviso.Canal);
        var notificacion = Assert.Single(_repositorio.Notificaciones, n => n.Tipo == TipoDeNotificacion.Respuesta);
        Assert.NotNull(notificacion.MensajeCorreoId);
        Assert.Null(notificacion.MensajeSmsId);
    }

    [Fact]
    public async Task Fuera_del_horario_la_respuesta_surte_efecto_a_la_apertura_del_siguiente_dia_habil_y_el_aviso_lo_dice()
    {
        await ResueltoAsync();
        _reloj.AhoraUtc = Lima(4, 18, 40); // viernes 04/09 a las 18:40

        await NotificarAsync();

        var notificacion = Assert.Single(_repositorio.Notificaciones, n => n.Tipo == TipoDeNotificacion.Respuesta);
        Assert.Equal(Lima(4, 18, 40), notificacion.DepositadaEn);
        Assert.Equal(Lima(7, 8), notificacion.SurteEfectoEn);
        Assert.All(Avisos(), aviso => Assert.Equal("07/09/2026 8:00 a. m.", aviso.Parametros["surte_efecto"]));
    }

    [Fact]
    public async Task Tras_firmar_el_expediente_vuelve_a_mesa_de_partes_y_el_responsable_que_preparo_la_respuesta_ya_no_notifica()
    {
        await ResueltoAsync();
        var version = _expediente.Version;

        var delResponsable = await NotificarAsync(_responsable);

        // T491 (enmienda 32, FR-303): solo mesa de partes notifica, con el expediente de vuelta en su área.
        Assert.Equal(AreaMesa, _expediente.AreaActualId);
        Assert.Null(_expediente.PersonaAsignadaId);
        Assert.NotNull(delResponsable.Error);
        Assert.Equal(version, _expediente.Version);
        Assert.Equal(EstadoDeExpediente.Resuelto, _expediente.Estado);
        Assert.True((await NotificarAsync(_mesa)).EsExito);
    }

    [Fact]
    public async Task El_responsable_de_otra_area_no_notifica_y_no_queda_nada()
    {
        await ResueltoAsync();
        var version = _expediente.Version;
        var publicaciones = _bandeja.Publicaciones;

        var notificado = await NotificarAsync(_responsableDeTesoreria);

        Assert.NotNull(notificado.Error);
        SinNotificar(version, publicaciones);
        Assert.Empty(Avisos());
    }

    [Fact]
    public async Task El_director_recibe_sin_permiso_aunque_sea_del_area_actual()
    {
        await ResueltoAsync();
        var version = _expediente.Version;
        var publicaciones = _bandeja.Publicaciones;

        var delDirector = await NotificarAsync(_director);
        var delDirectorDelArea = await NotificarAsync(_directorDeSecretaria);

        Assert.Equal("sin_permiso", delDirector.Error!.Codigo);
        Assert.Equal("sin_permiso", delDirectorDelArea.Error!.Codigo);
        SinNotificar(version, publicaciones);
    }

    [Fact]
    public async Task Quien_es_solicitante_o_beneficiario_no_notifica_su_propio_expediente()
    {
        await ResueltoAsync();
        var version = _expediente.Version;
        var publicaciones = _bandeja.Publicaciones;
        var mesaBeneficiaria = new ActorDeGestion(Guid.NewGuid(), Roles.MesaDePartes, AreaMesa, "idx-beneficiario");
        _repositorio.Agregar(mesaBeneficiaria);

        var notificado = await NotificarAsync(mesaBeneficiaria);

        Assert.Equal("expediente_propio", notificado.Error!.Codigo);
        Assert.Contains(CatalogoDeAcciones.ExpedienteAccesoDenegadoPropio, Acciones());
        SinNotificar(version, publicaciones);
    }

    [Fact]
    public async Task Si_el_documento_guardado_cambio_responde_documento_alterado_lo_audita_y_no_notifica()
    {
        await ResueltoAsync();
        var version = _expediente.Version;
        var publicaciones = _bandeja.Publicaciones;
        byte[] alterado = [.. Certificado];
        alterado[^2] ^= 0x01;
        _almacen.Objetos[Respuesta().ClaveObjeto] = alterado;

        var notificado = await NotificarAsync();

        Assert.Equal("documento_alterado", notificado.Error!.Codigo);
        Assert.Equal(TipoDeError.Conflicto, notificado.Error.Tipo);
        var alerta = Assert.Single(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.FirmaAlteracionDetectada);
        Assert.Equal(ResultadoDeAuditoria.Fallo, alerta.Resultado);
        Assert.Equal("firma", alerta.EntidadTipo);
        Assert.Equal(Firma().Id, alerta.EntidadId);
        Assert.Equal("documento_alterado", alerta.Motivo);
        Assert.Equal(_mesa.Id, alerta.ActorUsuarioId);
        SinNotificar(version, publicaciones);
        Assert.Empty(Avisos());
    }

    [Fact]
    public async Task Si_el_documento_firmado_ya_no_esta_en_el_almacen_responde_documento_alterado()
    {
        await ResueltoAsync();
        var version = _expediente.Version;
        _almacen.Objetos.Remove(Respuesta().ClaveObjeto);

        var notificado = await NotificarAsync();

        Assert.Equal("documento_alterado", notificado.Error!.Codigo);
        Assert.Contains(CatalogoDeAcciones.FirmaAlteracionDetectada, Acciones());
        SinNotificar(version, _bandeja.Publicaciones);
    }

    [Fact]
    public async Task Un_expediente_que_no_esta_resuelto_no_se_notifica_y_queda_auditado()
    {
        var solicitud = _expediente.TramiteCongelado.Requisitos[0].Id.ToString();
        await _gestion.VerificarYDerivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id,
            new EntradaVerificarYDerivar(_expediente.Version, [new FilaDeVerificacion(solicitud, true)], null, null, null, null), Ct);

        var notificado = await NotificarAsync();

        Assert.Equal("transicion_no_permitida", notificado.Error!.Codigo);
        Assert.Contains(CatalogoDeAcciones.ExpedienteTransicionRechazada, Acciones());
        Assert.Empty(_repositorio.Notificaciones);
    }

    [Fact]
    public async Task Con_una_version_vieja_responde_conflicto_de_estado_y_no_notifica()
    {
        await ResueltoAsync();
        var version = _expediente.Version;
        var publicaciones = _bandeja.Publicaciones;

        var notificado = await NotificarAsync(version: version - 1);

        Assert.Equal("conflicto_de_estado", notificado.Error!.Codigo);
        Assert.Contains(CatalogoDeAcciones.ExpedienteConflictoDeEstado, Acciones());
        SinNotificar(version, publicaciones);
    }

    [Fact]
    public async Task Si_otra_solicitud_notifica_primero_no_queda_nada_no_se_publican_avisos_y_responde_conflicto_de_estado()
    {
        await ResueltoAsync();
        var publicaciones = _bandeja.Publicaciones;
        // El guardado falla igual si otra solicitud ganó la versión o si chocó con la notificación de respuesta ya existente (FR-307).
        _repositorio.OtraSolicitudGanaLaCarrera = true;

        var notificado = await NotificarAsync();

        Assert.Equal("conflicto_de_estado", notificado.Error!.Codigo);
        Assert.Contains(CatalogoDeAcciones.ExpedienteConflictoDeEstado, Acciones());
        Assert.DoesNotContain(_repositorio.Notificaciones, n => n.Tipo == TipoDeNotificacion.Respuesta);
        Assert.DoesNotContain(_repositorio.Constancias, c => c.Tipo == TipoDeConstancia.Notificacion);
        Assert.DoesNotContain(_repositorio.Movimientos, m => m.Accion == AccionDeMovimiento.Notificado);
        Assert.Equal(publicaciones, _bandeja.Publicaciones);
    }

    // La vista del personal

    [Fact]
    public async Task El_resuelto_trae_para_mesa_de_partes_la_notificacion_prevista_con_el_correo_y_el_celular_ocultos()
    {
        await ResueltoAsync();

        var vista = (await VistaAsync(_mesa)).Valor;

        var prevista = Assert.IsType<NotificacionPrevistaVista>(vista.NotificacionPrevista);
        Assert.Equal("m•••••@ejemplo.pe", prevista.CorreoOculto);
        Assert.Equal("9•• ••• 321", prevista.CelularOculto);
        Assert.Equal(Ahora, prevista.SurteEfectoEn);
        Assert.True(prevista.DentroDelHorario);
        Assert.Null(vista.Notificacion);
        Assert.Contains(AccionDeTransicion.Notificar, vista.AccionesPermitidas);
    }

    [Fact]
    public async Task Fuera_del_horario_la_notificacion_prevista_dice_que_surtiria_efecto_a_la_apertura_del_siguiente_dia_habil()
    {
        await ResueltoAsync();
        _reloj.AhoraUtc = Lima(4, 18, 40);

        var prevista = (await VistaAsync(_mesa)).Valor.NotificacionPrevista!;

        Assert.Equal(Lima(7, 8), prevista.SurteEfectoEn);
        Assert.False(prevista.DentroDelHorario);
    }

    [Fact]
    public async Task Sin_celular_la_notificacion_prevista_no_trae_celular()
    {
        Solicitante("maria@ejemplo.pe", null);
        await ResueltoAsync();

        var prevista = (await VistaAsync(_mesa)).Valor.NotificacionPrevista!;

        Assert.Null(prevista.CelularOculto);
    }

    [Fact]
    public async Task Quien_no_puede_notificar_no_recibe_la_notificacion_prevista()
    {
        await ResueltoAsync();

        Assert.Null((await VistaAsync(_director)).Valor.NotificacionPrevista);
        Assert.Null((await VistaAsync(_responsableDeTesoreria)).Valor.NotificacionPrevista);
    }

    [Fact]
    public async Task El_notificado_trae_el_deposito_la_constancia_el_plazo_y_el_estado_de_los_avisos()
    {
        await ResueltoAsync();
        var vista = (await NotificarAsync()).Valor;

        Assert.Null(vista.NotificacionPrevista);
        var notificacion = Assert.IsType<NotificacionDeGestionVista>(vista.Notificacion);
        var constancia = Assert.Single(_repositorio.Constancias, c => c.Tipo == TipoDeConstancia.Notificacion);
        Assert.Equal(Ahora, notificacion.DepositadaEn);
        Assert.Equal(Ahora, notificacion.SurteEfectoEn);
        Assert.Equal(constancia.Id, notificacion.ConstanciaId);
        Assert.Equal("ABCD-1234-EFGH", notificacion.CodigoConstancia);
        Assert.Null(notificacion.PrimeraLecturaEn);
        Assert.Equal(Lima(9, 17), notificacion.PlazoConfirmacionHasta);
        Assert.Equal(EstadoDeAviso.Pendiente, notificacion.AvisoCorreo);
        Assert.Equal(EstadoDeAviso.Pendiente, notificacion.AvisoSms);
    }

    [Fact]
    public async Task El_estado_de_cada_aviso_se_lee_de_su_mensaje_y_un_intento_fallido_ya_cuenta_como_fallido()
    {
        await ResueltoAsync();
        await NotificarAsync();
        var notificacion = Assert.Single(_repositorio.Notificaciones, n => n.Tipo == TipoDeNotificacion.Respuesta);
        _repositorio.EstadosDeMensajes[notificacion.MensajeCorreoId!.Value] = new EstadoDeMensaje("enviado", 1);
        _repositorio.EstadosDeMensajes[notificacion.MensajeSmsId!.Value] = new EstadoDeMensaje("pendiente", 1);

        var vista = (await VistaAsync(_mesa)).Valor.Notificacion!;

        Assert.Equal(EstadoDeAviso.Enviado, vista.AvisoCorreo);
        Assert.Equal(EstadoDeAviso.Fallido, vista.AvisoSms);
    }

    [Fact]
    public async Task Sin_celular_el_notificado_no_trae_el_estado_del_sms()
    {
        Solicitante("maria@ejemplo.pe", null);
        await ResueltoAsync();

        var vista = (await NotificarAsync()).Valor.Notificacion!;

        Assert.Equal(EstadoDeAviso.Pendiente, vista.AvisoCorreo);
        Assert.Null(vista.AvisoSms);
    }

    [Theory]
    [InlineData("pendiente", 0, EstadoDeAviso.Pendiente)]
    [InlineData("pendiente", 1, EstadoDeAviso.Fallido)]
    [InlineData("pendiente", 4, EstadoDeAviso.Fallido)]
    [InlineData("fallido", 5, EstadoDeAviso.Fallido)]
    [InlineData("enviado", 1, EstadoDeAviso.Enviado)]
    [InlineData("enviado", 3, EstadoDeAviso.Enviado)]
    public void El_estado_del_aviso_es_enviado_fallido_desde_el_primer_intento_fallido_o_pendiente(string estado, int intentos, string esperado)
        => Assert.Equal(esperado, AvisosDeNotificacion.Estado(new EstadoDeMensaje(estado, intentos)));

    [Fact]
    public void Sin_mensaje_no_hay_estado_del_aviso() => Assert.Null(AvisosDeNotificacion.Estado(null));

    [Theory]
    [InlineData("maria@ejemplo.pe", "m•••••@ejemplo.pe")]
    [InlineData("j@correo.com", "j•••••@correo.com")]
    [InlineData("sin-arroba", "•••")]
    [InlineData(null, "•••")]
    public void El_correo_se_oculta_salvo_la_primera_letra_y_el_dominio(string? correo, string esperado)
        => Assert.Equal(esperado, DatosOcultos.Correo(correo));

    [Theory]
    [InlineData("987654321", "9•• ••• 321")]
    [InlineData("912345123", "9•• ••• 123")]
    public void El_celular_se_oculta_salvo_el_primer_digito_y_los_tres_ultimos(string celular, string esperado)
        => Assert.Equal(esperado, DatosOcultos.Celular(celular));

    // Bandejas

    [Theory]
    [InlineData("por_notificar", EstadoDeExpediente.Resuelto)]
    [InlineData("notificados", EstadoDeExpediente.Notificado)]
    public async Task Mesa_de_partes_ve_por_notificar_y_notificados_de_toda_la_institucion(string vista, string estado)
    {
        var bandeja = await _gestion.BandejaAsync(_mesa.Id, _mesa.Rol, vista, 1, Ct);

        Assert.True(bandeja.EsExito);
        Assert.Equal([estado], _repositorio.UltimoFiltro!.Estados);
        Assert.Null(_repositorio.UltimoFiltro.AreaId);
    }

    [Theory]
    [InlineData("por_notificar")]
    [InlineData("notificados")]
    public async Task El_responsable_de_area_no_tiene_por_notificar_ni_notificados_porque_solo_mesa_de_partes_notifica(string vista)
    {
        var bandeja = await _gestion.BandejaAsync(_responsable.Id, _responsable.Rol, vista, 1, Ct);

        Assert.Equal("sin_permiso", bandeja.Error!.Codigo); // T491 (FR-303)
    }

    [Theory]
    [InlineData("por_notificar")]
    [InlineData("notificados")]
    public async Task El_director_recibe_sin_permiso_en_por_notificar_y_notificados(string vista)
    {
        var bandeja = await _gestion.BandejaAsync(_directorDeSecretaria.Id, _directorDeSecretaria.Rol, vista, 1, Ct);

        Assert.Equal("sin_permiso", bandeja.Error!.Codigo);
    }

    // Archivar el notificado

    [Fact]
    public async Task Mesa_de_partes_archiva_el_notificado_con_motivo_y_queda_auditado()
    {
        await ResueltoAsync();
        await NotificarAsync();

        var archivado = await _gestion.ArchivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id,
            new EntradaConMotivo(_expediente.Version, "Trámite concluido y notificado."), Ct);

        Assert.True(archivado.EsExito, archivado.Error?.Codigo);
        Assert.Equal(EstadoDeExpediente.Archivado, _expediente.Estado);
        Assert.Contains(CatalogoDeAcciones.ExpedienteArchivado, Acciones());
        var movimiento = Assert.Single(_repositorio.Movimientos, m => m.Accion == AccionDeMovimiento.Archivado);
        Assert.Equal("Trámite concluido y notificado.", movimiento.Comentario);
        // El archivado sigue mostrando la notificación de su respuesta.
        Assert.NotNull(archivado.Valor.Notificacion);
    }

    [Fact]
    public async Task Mesa_de_partes_archiva_el_notificado_y_el_director_de_otra_area_recibe_sin_permiso()
    {
        await ResueltoAsync();
        await NotificarAsync();

        var deOtraArea = await _gestion.ArchivarAsync(_directorDeSecretaria.Id, _directorDeSecretaria.Rol, _expediente.Id,
            new EntradaConMotivo(_expediente.Version, "Trámite concluido."), Ct);
        var deMesa = await _gestion.ArchivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id,
            new EntradaConMotivo(_expediente.Version, "Trámite concluido."), Ct);

        Assert.Equal("sin_permiso", deOtraArea.Error!.Codigo);
        Assert.True(deMesa.EsExito, deMesa.Error?.Codigo);
    }

    [Fact]
    public async Task Archivar_un_resuelto_sin_notificar_responde_transicion_no_permitida()
    {
        await ResueltoAsync();

        var archivado = await _gestion.ArchivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id,
            new EntradaConMotivo(_expediente.Version, "Trámite concluido."), Ct);

        Assert.Equal("transicion_no_permitida", archivado.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.Resuelto, _expediente.Estado);
    }

    [Fact]
    public async Task Las_acciones_del_notificado_son_archivar_solo_para_mesa_de_partes_que_lo_tiene()
    {
        await ResueltoAsync();
        await NotificarAsync();

        Assert.Equal([AccionDeTransicion.Archivar], (await VistaAsync(_mesa)).Valor.AccionesPermitidas);
        Assert.Empty((await VistaAsync(_responsable)).Valor.AccionesPermitidas);
        Assert.Empty((await VistaAsync(_directorDeSecretaria)).Valor.AccionesPermitidas);
        Assert.Empty((await VistaAsync(_director)).Valor.AccionesPermitidas);
        Assert.Empty((await VistaAsync(_responsableDeTesoreria)).Valor.AccionesPermitidas);
    }

    // T496 (FR-316, FR-326, R-234): el PDF entregable con la hoja de firma

    [Fact]
    public async Task Al_notificar_se_genera_el_entregable_con_el_original_y_la_etiqueta_de_la_firma_y_se_guarda_aparte_con_su_huella()
    {
        await ResueltoAsync();

        var notificado = await NotificarAsync();

        Assert.True(notificado.EsExito, notificado.Error?.Codigo);
        var llamada = Assert.Single(_entregables.Llamadas);
        Assert.Equal(Certificado, llamada.Original);
        Assert.Equal(EtiquetasDeFirma.Firmada(Firma()), llamada.Etiqueta);
        Assert.Equal("Respuesta del expediente 2026-000123", llamada.Titulo);
        Assert.Equal(_repositorio.NombreDeLaInstitucion, llamada.Institucion); // T516: encabezado de la página final del sello
        var notificacion = Assert.Single(_repositorio.Notificaciones, n => n.Tipo == TipoDeNotificacion.Respuesta);
        Assert.False(string.IsNullOrEmpty(notificacion.EntregableClaveObjeto));
        Assert.NotEqual(Respuesta().ClaveObjeto, notificacion.EntregableClaveObjeto);
        var guardado = _almacen.Objetos[notificacion.EntregableClaveObjeto!];
        Assert.Equal(_entregables.Resultado, guardado);
        Assert.Equal(ReglasDeDocumentos.Huella(guardado), notificacion.EntregableSha256);
        Assert.NotEqual(Firma().Sha256, notificacion.EntregableSha256);
    }

    [Fact]
    public async Task El_original_conserva_su_contenido_y_su_huella_al_generar_el_entregable()
    {
        await ResueltoAsync();
        var huella = Firma().Sha256;

        await NotificarAsync();

        Assert.Equal(Certificado, _almacen.Objetos[Respuesta().ClaveObjeto]);
        Assert.Equal(huella, Respuesta().Sha256);
        Assert.Equal(huella, Firma().Sha256);
    }

    [Fact]
    public async Task Si_la_huella_del_original_no_coincide_no_se_genera_ningun_entregable()
    {
        await ResueltoAsync();
        var version = _expediente.Version;
        var objetos = _almacen.Objetos.Count;
        byte[] alterado = [.. Certificado];
        alterado[^2] ^= 0x01;
        _almacen.Objetos[Respuesta().ClaveObjeto] = alterado;

        var notificado = await NotificarAsync();

        Assert.Equal("documento_alterado", notificado.Error!.Codigo);
        Assert.Empty(_entregables.Llamadas);
        Assert.Equal(objetos, _almacen.Objetos.Count);
        SinNotificar(version, _bandeja.Publicaciones);
    }

    [Fact]
    public async Task Si_falla_la_generacion_no_se_deposita_nada_ni_se_guarda_el_entregable()
    {
        await ResueltoAsync();
        var version = _expediente.Version;
        var publicaciones = _bandeja.Publicaciones;
        var objetos = _almacen.Objetos.Count;
        _entregables.Falla = true;

        await Assert.ThrowsAsync<AlmacenamientoNoDisponibleException>(() => NotificarAsync());

        Assert.Equal(objetos, _almacen.Objetos.Count);
        SinNotificar(version, publicaciones);
        Assert.Empty(Avisos());
    }

    // La observación también enlaza sus avisos (FR-306)

    [Fact]
    public async Task La_observacion_notificada_anota_los_mensajes_de_sus_avisos()
    {
        var solicitud = _expediente.TramiteCongelado.Requisitos[0].Id.ToString();

        var observado = await _gestion.ObservarAsync(_mesa.Id, _mesa.Rol, _expediente.Id,
            new EntradaObservar(_expediente.Version, "La solicitud no tiene firma.", [solicitud]), Ct);

        Assert.True(observado.EsExito, observado.Error?.Codigo);
        var notificacion = Assert.Single(_repositorio.Notificaciones, n => n.Tipo == TipoDeNotificacion.Observacion);
        Assert.Equal(_bandeja.Ids[0], notificacion.MensajeCorreoId);
        Assert.Equal(_bandeja.Ids[1], notificacion.MensajeSmsId);
    }
}

/// <summary>Generador del entregable de pruebas: guarda lo que recibió y devuelve un resultado fijo distinto del original.</summary>
internal sealed class GeneradorDeEntregableFalso : IGeneradorDeEntregable
{
    public List<(byte[] Original, EtiquetaDeFirmaVista Etiqueta, string Titulo, string Institucion)> Llamadas { get; } = [];

    public byte[] Resultado { get; } = Encoding.ASCII.GetBytes("%PDF-1.7\nentregable con hoja de firma\n%%EOF");

    public bool Falla { get; set; }

    public Task<byte[]> GenerarAsync(
        ReadOnlyMemory<byte> original, EtiquetaDeFirmaVista etiqueta, string titulo, string nombreDeLaInstitucion, CancellationToken cancelacion)
    {
        if (Falla)
        {
            throw new AlmacenamientoNoDisponibleException();
        }

        Llamadas.Add((original.ToArray(), etiqueta, titulo, nombreDeLaInstitucion));
        return Task.FromResult(Resultado);
    }
}
