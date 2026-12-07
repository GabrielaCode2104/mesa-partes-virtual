using System.Text;
using MesaPartes.Application.Expedientes;
using MesaPartes.Application.Gestion;
using MesaPartes.Application.Tests.Gestion;
using MesaPartes.Application.Tests.Presentacion;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Expedientes;

/// <summary>
/// T288 (FR-215, FR-231, FR-233, FR-243): subsanación del administrado y su seguimiento con puertos en memoria. Mesa de partes
/// observa con <see cref="ServicioDeGestion"/>; la solicitante sube el documento corregido, subsana dentro del plazo y el
/// expediente vuelve a revisión con el plazo reanudado. Septiembre de 2026, lunes a viernes de 8:00 a 17:00; el expediente
/// gratuito de 10 días se presentó el martes 01/09 a las 10:00 y se observa el miércoles 02/09 con 2 días hábiles para subsanar.
/// </summary>
public sealed class SubsanacionTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid AreaMesa = Guid.NewGuid();
    private static readonly DateTimeOffset Presentado = new(2026, 9, 1, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ahora = new(2026, 9, 2, 15, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly RepositorioDeGestionFalso _repositorio = new();
    private readonly RepositorioDeExpedientesFalso _expedientes = new();
    private readonly AlmacenDeDocumentosFalso _almacen = new();
    private readonly AuditoriaDePresentacionFalsa _auditoria = new();
    private readonly RelojDePresentacion _reloj = new(Ahora);
    private readonly ServicioDeGestion _gestion;
    private readonly ServicioDeMisExpedientes _misExpedientes;
    private readonly ServicioDeSubsanacion _subsanacion;
    private readonly Guid _solicitante = Guid.NewGuid();
    private readonly ActorDeGestion _mesa = new(Guid.NewGuid(), Roles.MesaDePartes, AreaMesa, "idx-mesa");
    private readonly Expediente _expediente;

    public SubsanacionTests()
    {
        var contexto = new ContextoDePresentacionFalso(Institucion);
        _gestion = new ServicioDeGestion(
            _repositorio, _almacen, new CalendarioFalso(), new BandejaFalsa(), _auditoria, contexto, _reloj, new GeneradorDeCodigosFalso());
        _misExpedientes = new ServicioDeMisExpedientes(_expedientes, _almacen, _auditoria, contexto, _reloj);
        _subsanacion = new ServicioDeSubsanacion(_repositorio, _misExpedientes, _almacen, new CalendarioFalso(), _auditoria, contexto, _reloj);
        _repositorio.Agregar(_mesa);
        _expedientes.Observaciones = _repositorio.Observaciones;
        _expedientes.Notificaciones = _repositorio.Notificaciones;
        _expedientes.Constancias = _repositorio.Constancias;

        var tramite = Tramite.Crear(Institucion, "Constancia de estudios", "Constancia.", Dinero.Crear(0m).Valor, 10, AreaMesa,
            [new NuevoRequisito("Solicitud dirigida al director", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre)],
            [new NuevoPaso(AreaMesa, AccionDePaso.RevisarRequisitos)]).Valor;
        var horario = HorarioDeAtencion.Crear([.. Enumerable.Range(1, 5).Select(d => new TramoDeAtencion(d, new TimeOnly(8, 0), new TimeOnly(17, 0)))]).Valor;
        _expediente = Expediente.Presentar(Institucion, NumeroDeExpediente.Crear(2026, 7), TramiteCongelado.Desde(tramite), _solicitante,
            Guid.NewGuid(), Presentado, horario, new HashSet<DateOnly>()).Valor.Expediente;
        _repositorio.Agregar(new ExpedienteParaGestion(
            _expediente, "idx-solicitante", "idx-solicitante", RelacionConElBeneficiario.Propio, "rosa@ejemplo.pe", Guid.NewGuid(), null));
        _expedientes.Expedientes.Add(_expediente);
    }

    private string Solicitud => _expediente.TramiteCongelado.Requisitos[0].Id.ToString();

    private Guid SolicitudId => _expediente.TramiteCongelado.Requisitos[0].Id;

    private static byte[] Pdf() => Encoding.ASCII.GetBytes("%PDF-1.7\nsolicitud firmada\n%%EOF");

    private List<string> Acciones() => [.. _auditoria.Eventos.Select(e => e.Accion)];

    private async Task ObservarAsync(string motivo = "La solicitud no tiene firma.")
    {
        var observado = await _gestion.ObservarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, new EntradaObservar(_expediente.Version, motivo, [Solicitud]), Ct);
        Assert.True(observado.EsExito);
    }

    private async Task<Guid> SubirCorreccionAsync()
    {
        var subida = await _subsanacion.SubirCorreccionAsync(_solicitante, _expediente.Id, SolicitudId, "solicitud firmada.pdf", Pdf(), Ct);
        Assert.True(subida.EsExito);
        return subida.Valor.Id;
    }

    // Subir el documento corregido

    [Fact]
    public async Task Subir_un_documento_corregido_a_un_observado_lo_guarda_como_subsanacion_y_lo_audita()
    {
        await ObservarAsync();

        var subida = await _subsanacion.SubirCorreccionAsync(_solicitante, _expediente.Id, SolicitudId, "solicitud firmada.pdf", Pdf(), Ct);

        Assert.True(subida.EsExito);
        Assert.Equal(RolDeAdjunto.Subsanacion, subida.Valor.Rol);
        Assert.Equal("solicitud firmada.pdf", subida.Valor.Nombre);
        var adjunto = Assert.Single(_repositorio.Adjuntos);
        Assert.Equal(_expediente.Id, adjunto.ExpedienteId);
        Assert.Equal(Pdf(), _almacen.Objetos[adjunto.ClaveObjeto]);
        var evento = Assert.Single(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.AdjuntoSubido);
        Assert.Equal(_solicitante, evento.ActorUsuarioId);
        Assert.Equal(Roles.Administrado, evento.ActorRol);
        Assert.Equal(adjunto.Id, evento.EntidadId);
    }

    [Fact]
    public async Task Sin_observacion_pendiente_subir_es_transicion_no_permitida_auditada_y_no_guarda_nada()
    {
        var subida = await _subsanacion.SubirCorreccionAsync(_solicitante, _expediente.Id, SolicitudId, "solicitud.pdf", Pdf(), Ct);

        Assert.Equal("transicion_no_permitida", subida.Error!.Codigo);
        Assert.Equal(TipoDeError.Conflicto, subida.Error.Tipo);
        Assert.Empty(_repositorio.Adjuntos);
        Assert.Empty(_almacen.Objetos);
        Assert.Contains(CatalogoDeAcciones.ExpedienteTransicionRechazada, Acciones());
    }

    [Fact]
    public async Task Un_formato_no_permitido_se_rechaza_se_audita_y_no_queda_en_el_almacen()
    {
        await ObservarAsync();

        var subida = await _subsanacion.SubirCorreccionAsync(_solicitante, _expediente.Id, SolicitudId, "solicitud.txt", Encoding.ASCII.GetBytes("hola"), Ct);

        Assert.Equal("archivo_no_permitido", subida.Error!.Codigo);
        Assert.Empty(_repositorio.Adjuntos);
        Assert.Empty(_almacen.Objetos);
        Assert.Contains(CatalogoDeAcciones.AdjuntoRechazado, Acciones());
    }

    [Fact]
    public async Task Otro_administrado_recibe_no_encontrado_al_subir_y_al_subsanar_sin_cambiar_nada()
    {
        await ObservarAsync();
        var adjunto = await SubirCorreccionAsync();
        var otro = Guid.NewGuid();

        var subida = await _subsanacion.SubirCorreccionAsync(otro, _expediente.Id, SolicitudId, "solicitud.pdf", Pdf(), Ct);
        var subsanado = await _subsanacion.SubsanarAsync(otro, _expediente.Id, [adjunto], null, Ct);

        Assert.Equal("no_encontrado", subida.Error!.Codigo);
        Assert.Equal("no_encontrado", subsanado.Error!.Codigo);
        Assert.Single(_repositorio.Adjuntos);
        Assert.Equal(EstadoDeExpediente.Observado, _expediente.Estado);
    }

    // Subsanar

    [Fact]
    public async Task Subsanar_en_plazo_vuelve_a_revision_reanuda_el_plazo_y_queda_auditado_una_vez()
    {
        var venciaEn = _expediente.VenceEn!.Value;
        await ObservarAsync();
        var adjunto = await SubirCorreccionAsync();
        _reloj.AhoraUtc = Ahora.AddDays(1);

        var subsanado = await _subsanacion.SubsanarAsync(_solicitante, _expediente.Id, [adjunto], null, Ct);

        Assert.True(subsanado.EsExito);
        var vista = subsanado.Valor;
        Assert.Equal(EstadoDeExpediente.EnRevision, vista.Resumen.Estado);
        Assert.False(vista.PlazoSuspendido);
        Assert.True(vista.VenceEn > venciaEn);
        Assert.Null(vista.Observacion);
        Assert.Equal(
            [AccionDeMovimiento.Subsanado, AccionDeMovimiento.PlazoReanudado],
            _repositorio.Movimientos.OrderBy(m => m.Secuencia).TakeLast(2).Select(m => m.Accion));
        Assert.Equal(EstadoDeObservacion.Subsanada, Assert.Single(_repositorio.Observaciones).Estado);
        var evento = Assert.Single(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.ExpedienteSubsanado);
        Assert.Equal(_solicitante, evento.ActorUsuarioId);
        Assert.Equal(Roles.Administrado, evento.ActorRol);
        Assert.Equal(_expediente.Id, evento.EntidadId);
    }

    [Fact]
    public async Task El_comentario_de_la_subsanacion_llega_al_movimiento_subsanado_guardado()
    {
        // T391 (enmienda 13): el comentario que acepta el contrato no se descarta.
        await ObservarAsync();
        var adjunto = await SubirCorreccionAsync();

        var subsanado = await _subsanacion.SubsanarAsync(_solicitante, _expediente.Id, [adjunto], "Adjunto la solicitud firmada.", Ct);

        Assert.True(subsanado.EsExito);
        var movimiento = Assert.Single(_repositorio.Movimientos, m => m.Accion == AccionDeMovimiento.Subsanado);
        Assert.Equal("Adjunto la solicitud firmada.", movimiento.Comentario);
    }

    [Fact]
    public async Task Subsanar_sin_documentos_corregidos_es_validacion()
    {
        await ObservarAsync();

        var subsanado = await _subsanacion.SubsanarAsync(_solicitante, _expediente.Id, [], null, Ct);

        Assert.Equal("validacion", subsanado.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.Observado, _expediente.Estado);
        Assert.DoesNotContain(CatalogoDeAcciones.ExpedienteSubsanado, Acciones());
    }

    [Fact]
    public async Task Un_documento_que_no_es_una_correccion_de_la_observacion_pendiente_es_validacion()
    {
        await ObservarAsync("La solicitud no tiene firma.");
        var primera = await SubirCorreccionAsync();
        Assert.True((await _subsanacion.SubsanarAsync(_solicitante, _expediente.Id, [primera], null, Ct)).EsExito);
        _reloj.AhoraUtc = Ahora.AddHours(2); // la segunda observación llega después
        await ObservarAsync("La firma no es legible.");

        var conLaAnterior = await _subsanacion.SubsanarAsync(_solicitante, _expediente.Id, [primera], null, Ct);
        var conUnoAjeno = await _subsanacion.SubsanarAsync(_solicitante, _expediente.Id, [Guid.NewGuid()], null, Ct);

        Assert.Equal("validacion", conLaAnterior.Error!.Codigo);
        Assert.Equal("validacion", conUnoAjeno.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.Observado, _expediente.Estado);
    }

    [Fact]
    public async Task Se_puede_observar_y_subsanar_varias_veces()
    {
        await ObservarAsync("La solicitud no tiene firma.");
        Assert.True((await _subsanacion.SubsanarAsync(_solicitante, _expediente.Id, [await SubirCorreccionAsync()], null, Ct)).EsExito);
        await ObservarAsync("La firma no es legible.");

        var segunda = await _subsanacion.SubsanarAsync(_solicitante, _expediente.Id, [await SubirCorreccionAsync()], null, Ct);

        Assert.True(segunda.EsExito);
        Assert.All(_repositorio.Observaciones, o => Assert.Equal(EstadoDeObservacion.Subsanada, o.Estado));
        Assert.Equal(2, _repositorio.Observaciones.Count);
    }

    [Fact]
    public async Task Con_el_plazo_de_subsanacion_vencido_no_se_subsana_y_queda_auditado_el_rechazo()
    {
        await ObservarAsync();
        var adjunto = await SubirCorreccionAsync();
        _reloj.AhoraUtc = Ahora.AddDays(10);

        var subsanado = await _subsanacion.SubsanarAsync(_solicitante, _expediente.Id, [adjunto], null, Ct);

        Assert.Equal("transicion_no_permitida", subsanado.Error!.Codigo);
        Assert.Equal(TipoDeError.Conflicto, subsanado.Error.Tipo);
        Assert.Equal(EstadoDeExpediente.Observado, _expediente.Estado);
        Assert.Contains(CatalogoDeAcciones.ExpedienteTransicionRechazada, Acciones());
        Assert.DoesNotContain(CatalogoDeAcciones.ExpedienteSubsanado, Acciones());
    }

    [Fact]
    public async Task Si_otra_solicitud_cambio_el_expediente_antes_de_guardar_es_conflicto_de_estado_sin_subsanar()
    {
        await ObservarAsync();
        var adjunto = await SubirCorreccionAsync();
        _repositorio.OtraSolicitudGanaLaCarrera = true;

        var subsanado = await _subsanacion.SubsanarAsync(_solicitante, _expediente.Id, [adjunto], null, Ct);

        Assert.Equal("conflicto_de_estado", subsanado.Error!.Codigo);
        Assert.DoesNotContain(_repositorio.Movimientos, m => m.Accion == AccionDeMovimiento.Subsanado);
        Assert.Contains(CatalogoDeAcciones.ExpedienteConflictoDeEstado, Acciones());
    }

    // Seguimiento (FR-233)

    [Fact]
    public async Task El_seguimiento_de_un_observado_muestra_la_observacion_con_los_requisitos_por_su_texto()
    {
        await ObservarAsync();
        var observacion = Assert.Single(_repositorio.Observaciones);

        var seguimiento = (await _misExpedientes.ObtenerAsync(_solicitante, _expediente.Id, Ct)).Valor;

        Assert.True(seguimiento.PlazoSuspendido);
        var vista = seguimiento.Observacion!;
        Assert.Equal("La solicitud no tiene firma.", vista.Motivo);
        Assert.Equal(["Solicitud dirigida al director"], vista.Requisitos);
        Assert.Equal(observacion.PlazoSubsanacionHasta, vista.SubsanarHasta);
        Assert.False(vista.Vencida);
    }

    [Fact]
    public async Task Pasado_el_plazo_el_seguimiento_marca_la_observacion_vencida()
    {
        await ObservarAsync();
        _reloj.AhoraUtc = Ahora.AddDays(10);

        var seguimiento = (await _misExpedientes.ObtenerAsync(_solicitante, _expediente.Id, Ct)).Valor;

        Assert.True(seguimiento.Observacion!.Vencida);
    }

    [Fact]
    public async Task Sin_observacion_pendiente_el_seguimiento_no_trae_observacion_ni_plazo_suspendido()
    {
        var seguimiento = (await _misExpedientes.ObtenerAsync(_solicitante, _expediente.Id, Ct)).Valor;

        Assert.Null(seguimiento.Observacion);
        Assert.False(seguimiento.PlazoSuspendido);
    }

    // Enmienda 20 (T406, FR-250, FR-294): la observación se notifica en la casilla

    [Fact]
    public async Task El_seguimiento_trae_cuando_surte_efecto_la_notificacion_de_la_observacion()
    {
        _reloj.AhoraUtc = new DateTimeOffset(2026, 9, 4, 23, 0, 0, TimeSpan.Zero); // viernes a las 18:00 en Lima
        await ObservarAsync();

        var observacion = (await _misExpedientes.ObtenerAsync(_solicitante, _expediente.Id, Ct)).Valor.Observacion!;

        Assert.Equal(new DateTimeOffset(2026, 9, 7, 13, 0, 0, TimeSpan.Zero), observacion.SurteEfectoEn); // lunes a las 8:00
        Assert.Equal(new DateTimeOffset(2026, 9, 9, 22, 0, 0, TimeSpan.Zero), observacion.SubsanarHasta);
    }

    [Fact]
    public async Task La_constancia_de_notificacion_trae_cuando_surte_efecto()
    {
        _reloj.AhoraUtc = new DateTimeOffset(2026, 9, 4, 23, 0, 0, TimeSpan.Zero);
        await ObservarAsync();

        var constancias = (await _misExpedientes.ConstanciasAsync(_solicitante, _expediente.Id, Ct)).Valor;

        var constancia = Assert.Single(constancias);
        Assert.Equal(TipoDeConstancia.Notificacion, constancia.Tipo);
        Assert.Equal(new DateTimeOffset(2026, 9, 4, 23, 0, 0, TimeSpan.Zero), constancia.EmitidaEn);
        Assert.Equal(new DateTimeOffset(2026, 9, 7, 13, 0, 0, TimeSpan.Zero), constancia.SurteEfectoEn);
        Assert.Equal(constancia, (await _misExpedientes.ConstanciaAsync(_solicitante, constancia.Id, Ct)).Valor);
    }

    // Enmienda 19 (T399, FR-292): el documento corregido responde a un requisito observado y reemplaza al anterior

    /// <summary>El documento que la solicitante presentó con el expediente para el requisito de la solicitud.</summary>
    private Adjunto AgregarOriginal()
    {
        var original = new Adjunto
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = Institucion,
            ExpedienteId = _expediente.Id,
            Rol = RolDeAdjunto.Requisito,
            RequisitoId = SolicitudId,
            NombreOriginalEnClaro = "solicitud.pdf",
            TipoContenido = "pdf",
            TamanoBytes = 1024,
            Sha256 = new string('a', 64),
            ClaveObjeto = "original",
            SubidoEn = Presentado,
        };
        _repositorio.Adjuntos.Add(original);
        return original;
    }

    private async Task<ExpedienteDeGestionVista> VistaDelPersonalAsync()
    {
        var vista = await _gestion.ObtenerAsync(_mesa.Id, _mesa.Rol, _expediente.Id, Ct);
        Assert.True(vista.EsExito);
        return vista.Valor;
    }

    [Fact]
    public async Task El_documento_corregido_guarda_el_requisito_observado_que_corrige()
    {
        await ObservarAsync();

        var subida = await _subsanacion.SubirCorreccionAsync(_solicitante, _expediente.Id, SolicitudId, "solicitud firmada.pdf", Pdf(), Ct);

        Assert.True(subida.EsExito);
        Assert.Equal(SolicitudId, subida.Valor.RequisitoId);
        Assert.Equal(SolicitudId, Assert.Single(_repositorio.Adjuntos).RequisitoId);
    }

    [Fact]
    public async Task Un_documento_sin_requisito_o_de_un_requisito_no_observado_es_validacion_y_no_se_guarda()
    {
        await ObservarAsync();

        var sinRequisito = await _subsanacion.SubirCorreccionAsync(_solicitante, _expediente.Id, null, "solicitud.pdf", Pdf(), Ct);
        var noObservado = await _subsanacion.SubirCorreccionAsync(_solicitante, _expediente.Id, Guid.NewGuid(), "solicitud.pdf", Pdf(), Ct);

        Assert.Equal("validacion", sinRequisito.Error?.Codigo);
        Assert.Equal("validacion", noObservado.Error?.Codigo);
        Assert.Empty(_repositorio.Adjuntos);
        Assert.Empty(_almacen.Objetos);
    }

    [Fact]
    public async Task El_seguimiento_trae_cada_requisito_observado_con_su_clave_y_el_documento_que_pide()
    {
        await ObservarAsync();

        var observacion = (await _misExpedientes.ObtenerAsync(_solicitante, _expediente.Id, Ct)).Valor.Observacion!;

        var requisito = Assert.Single(observacion.RequisitosObservados!);
        Assert.Equal(new RequisitoObservadoVista(Solicitud, "Solicitud dirigida al director", "Solicitud"), requisito);
    }

    [Fact]
    public async Task Al_subsanar_la_observacion_guarda_los_documentos_enviados_y_el_movimiento_subsanado()
    {
        await ObservarAsync();
        var enviado = await SubirCorreccionAsync();
        await SubirCorreccionAsync(); // subido y no enviado

        Assert.True((await _subsanacion.SubsanarAsync(_solicitante, _expediente.Id, [enviado], null, Ct)).EsExito);

        var observacion = Assert.Single(_repositorio.Observaciones);
        Assert.Equal([enviado], observacion.AdjuntosDeSubsanacion);
        Assert.Equal(_repositorio.Movimientos.Single(m => m.Accion == AccionDeMovimiento.Subsanado).Id, observacion.MovimientoSubsanadoId);
    }

    [Fact]
    public async Task Para_el_personal_el_original_queda_reemplazado_y_un_documento_no_enviado_no_se_ve()
    {
        var original = AgregarOriginal();
        await ObservarAsync();
        var enviado = await SubirCorreccionAsync();
        var noEnviado = await SubirCorreccionAsync();
        Assert.True((await _subsanacion.SubsanarAsync(_solicitante, _expediente.Id, [enviado], null, Ct)).EsExito);

        var adjuntos = (await VistaDelPersonalAsync()).Adjuntos;

        Assert.Equal([original.Id, enviado], adjuntos.Select(a => a.Id));
        Assert.True(adjuntos.Single(a => a.Id == original.Id).Reemplazado);
        Assert.False(adjuntos.Single(a => a.Id == enviado).Reemplazado);
        Assert.DoesNotContain(adjuntos, a => a.Id == noEnviado);
    }

    [Fact]
    public async Task Mientras_no_se_envia_la_subsanacion_el_original_sigue_vigente_y_la_correccion_no_se_ve()
    {
        var original = AgregarOriginal();
        await ObservarAsync();
        await SubirCorreccionAsync();

        var adjunto = Assert.Single((await VistaDelPersonalAsync()).Adjuntos);

        Assert.Equal(original.Id, adjunto.Id);
        Assert.False(adjunto.Reemplazado);
    }

    [Fact]
    public async Task La_hoja_de_ruta_trae_los_requisitos_en_observado_y_los_documentos_en_subsanado()
    {
        await ObservarAsync();
        var enviado = await SubirCorreccionAsync();
        Assert.True((await _subsanacion.SubsanarAsync(_solicitante, _expediente.Id, [enviado], null, Ct)).EsExito);

        var movimientos = (await VistaDelPersonalAsync()).Movimientos;

        var observado = movimientos.Single(m => m.Accion == AccionDeMovimiento.Observado);
        var subsanado = movimientos.Single(m => m.Accion == AccionDeMovimiento.Subsanado);
        Assert.Equal(["Solicitud dirigida al director"], observado.RequisitosObservados);
        Assert.Null(observado.Adjuntos);
        Assert.Equal([enviado], subsanado.Adjuntos);
        Assert.Null(subsanado.RequisitosObservados);
        Assert.All(movimientos.Where(m => m.Accion is not (AccionDeMovimiento.Observado or AccionDeMovimiento.Subsanado)),
            m => Assert.True(m.RequisitosObservados is null && m.Adjuntos is null));
    }
}
