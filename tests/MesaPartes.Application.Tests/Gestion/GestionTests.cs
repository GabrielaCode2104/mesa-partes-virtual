using System.Text;
using MesaPartes.Application.Gestion;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Tests.Presentacion;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Notificaciones;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Gestion;

/// <summary>
/// T280 (FR-229 a FR-240, FR-263, FR-266): casos de uso de <c>Application.Gestion</c> con puertos en memoria. Cada comando
/// identifica a la persona por su cuenta y su rol, aplica la regla del propio expediente antes de todo, compara la versión que vio
/// la persona, delega la transición en el expediente y audita lo que ocurrió, también los rechazos. Septiembre de 2026, lunes a
/// viernes de 8:00 a 17:00; el expediente gratuito de 10 días se presentó el martes 01/09 a las 10:00.
/// </summary>
public sealed class GestionTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid AreaMesa = Guid.NewGuid();
    private static readonly Guid AreaSecretaria = Guid.NewGuid();
    private static readonly Guid AreaDireccion = Guid.NewGuid();
    private static readonly Guid AreaTesoreria = Guid.NewGuid();
    private static readonly DateTimeOffset Presentado = new(2026, 9, 1, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ahora = new(2026, 9, 2, 15, 0, 0, TimeSpan.Zero); // miércoles 10:00 en Lima

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly RepositorioDeGestionFalso _repositorio = new();
    private readonly AlmacenDeDocumentosFalso _almacen = new();
    private readonly BandejaFalsa _bandeja = new();
    private readonly AuditoriaDePresentacionFalsa _auditoria = new();
    private readonly RelojDePresentacion _reloj = new(Ahora);
    private readonly ServicioDeGestion _gestion;
    private readonly Guid _solicitante = Guid.NewGuid();
    private readonly Guid _casilla = Guid.NewGuid();
    private readonly ActorDeGestion _mesa = new(Guid.NewGuid(), Roles.MesaDePartes, AreaMesa, "idx-mesa");
    private readonly ActorDeGestion _responsable = new(Guid.NewGuid(), Roles.ResponsableDeArea, AreaSecretaria, "idx-responsable");
    private readonly ActorDeGestion _director = new(Guid.NewGuid(), Roles.Director, AreaDireccion, "idx-director");
    private readonly Expediente _expediente;

    public GestionTests()
    {
        _gestion = Gestion(OpcionesDeMensajeria.Encendido);
        _repositorio.Agregar(_mesa);
        _repositorio.Agregar(_responsable);
        _repositorio.Agregar(_director);
        _expediente = NuevoExpediente();
    }

    private Expediente NuevoExpediente(string relacion = RelacionConElBeneficiario.Propio)
    {
        var tramite = Tramite.Crear(Institucion, "Constancia de estudios", "Constancia.", Dinero.Crear(0m).Valor, 10, AreaMesa,
            [new NuevoRequisito("Solicitud dirigida al director", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre)],
            [
                new NuevoPaso(AreaMesa, AccionDePaso.RevisarRequisitos),
                // T489: el documento resultado lo sube el área del paso «Aprobar y firmar»; en este escenario es la de quien atiende.
                new NuevoPaso(AreaSecretaria, AccionDePaso.AprobarFirmar),
                new NuevoPaso(AreaDireccion, AccionDePaso.RevisarVistoBueno),
            ]).Valor;
        var horario = HorarioDeAtencion.Crear([.. Enumerable.Range(1, 5).Select(d => new TramoDeAtencion(d, new TimeOnly(8, 0), new TimeOnly(17, 0)))]).Valor;
        var expediente = Expediente.Presentar(Institucion, NumeroDeExpediente.Crear(2026, 7), TramiteCongelado.Desde(tramite), _solicitante,
            Guid.NewGuid(), Presentado, horario, new HashSet<DateOnly>()).Valor.Expediente;
        _repositorio.Agregar(new ExpedienteParaGestion(
            expediente, "idx-solicitante", "idx-beneficiario", relacion, "rosa@ejemplo.pe", _casilla, "987654321"));
        return expediente;
    }

    private string Solicitud => _expediente.TramiteCongelado.Requisitos[0].Id.ToString();

    private EntradaVerificarYDerivar TodoConforme(int version = 1, Guid? area = null, string? motivoDesvio = null)
        => new(version, [new FilaDeVerificacion(Solicitud, true)], area, null, null, motivoDesvio);

    private async Task DerivarASecretariaAsync()
        => Assert.True((await _gestion.VerificarYDerivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, TodoConforme(), Ct)).EsExito);

    private async Task TomarAsync()
    {
        await DerivarASecretariaAsync();
        Assert.True((await _gestion.TomarAsync(_responsable.Id, _responsable.Rol, _expediente.Id, _expediente.Version, Ct)).EsExito);
    }

    private static byte[] Pdf() => Encoding.ASCII.GetBytes("%PDF-1.7\nrespuesta del colegio\n%%EOF");

    private List<string> Acciones() => [.. _auditoria.Eventos.Select(e => e.Accion)];

    // Bandejas (FR-237)

    [Fact]
    public async Task Mesa_de_partes_ve_los_expedientes_en_revision_sin_filtro_de_area_y_excluyendo_los_suyos()
    {
        var bandeja = await _gestion.BandejaAsync(_mesa.Id, _mesa.Rol, "en_revision", 1, Ct);

        Assert.True(bandeja.EsExito);
        Assert.Equal(_expediente.Id, Assert.Single(bandeja.Valor.Elementos).Id);
        var filtro = _repositorio.UltimoFiltro!;
        Assert.Equal([EstadoDeExpediente.EnRevision], filtro.Estados);
        Assert.Null(filtro.AreaId);
        Assert.Equal(_mesa.Id, filtro.ActorId);
        Assert.Equal("idx-mesa", filtro.ActorDniIdx);
    }

    [Fact]
    public async Task La_vista_observados_de_mesa_de_partes_pide_los_observados()
    {
        await _gestion.BandejaAsync(_mesa.Id, _mesa.Rol, "observados", 2, Ct);

        Assert.Equal([EstadoDeExpediente.Observado], _repositorio.UltimoFiltro!.Estados);
        Assert.Equal(2, _repositorio.UltimaPagina);
    }

    [Theory]
    [InlineData("derivados", EstadoDeExpediente.Derivado)]
    [InlineData("en_atencion", EstadoDeExpediente.EnAtencion)]
    public async Task El_responsable_de_area_ve_solo_su_area(string vista, string estado)
    {
        await _gestion.BandejaAsync(_responsable.Id, _responsable.Rol, vista, 1, Ct);

        Assert.Equal([estado], _repositorio.UltimoFiltro!.Estados);
        Assert.Equal(AreaSecretaria, _repositorio.UltimoFiltro.AreaId);
    }

    [Fact]
    public async Task El_director_ve_los_expedientes_para_aprobacion()
    {
        await _gestion.BandejaAsync(_director.Id, _director.Rol, "para_aprobacion", 1, Ct);

        Assert.Equal([EstadoDeExpediente.ParaAprobacion], _repositorio.UltimoFiltro!.Estados);
    }

    [Theory]
    [InlineData("derivados", EstadoDeExpediente.Derivado)]
    [InlineData("en_atencion", EstadoDeExpediente.EnAtencion)]
    public async Task El_director_con_area_ve_lo_derivado_y_en_atencion_de_su_area(string vista, string estado)
    {
        // Enmienda 19 (FR-237).
        var bandeja = await _gestion.BandejaAsync(_director.Id, _director.Rol, vista, 1, Ct);

        Assert.True(bandeja.EsExito);
        Assert.Equal([estado], _repositorio.UltimoFiltro!.Estados);
        Assert.Equal(AreaDireccion, _repositorio.UltimoFiltro.AreaId);
    }

    [Theory]
    [InlineData("derivados")]
    [InlineData("en_atencion")]
    public async Task El_director_sin_area_no_tiene_las_bandejas_de_area(string vista)
    {
        var sinArea = new ActorDeGestion(Guid.NewGuid(), Roles.Director, null, "idx-director-2");
        _repositorio.Agregar(sinArea);

        var bandeja = await _gestion.BandejaAsync(sinArea.Id, sinArea.Rol, vista, 1, Ct);
        var paraAprobacion = await _gestion.BandejaAsync(sinArea.Id, sinArea.Rol, "para_aprobacion", 1, Ct);

        Assert.Equal("sin_permiso", bandeja.Error!.Codigo);
        Assert.True(paraAprobacion.EsExito);
        Assert.Null(_repositorio.UltimoFiltro!.AreaId);
    }

    [Fact]
    public async Task El_director_con_area_atiende_lo_derivado_a_su_area_y_el_de_otra_area_no_tiene_acciones()
    {
        var directorDeSecretaria = new ActorDeGestion(Guid.NewGuid(), Roles.Director, AreaSecretaria, "idx-director-2");
        _repositorio.Agregar(directorDeSecretaria);
        await DerivarASecretariaAsync();

        var ajena = await _gestion.ObtenerAsync(_director.Id, _director.Rol, _expediente.Id, Ct);
        var propia = await _gestion.ObtenerAsync(directorDeSecretaria.Id, directorDeSecretaria.Rol, _expediente.Id, Ct);
        var tomado = await _gestion.TomarAsync(directorDeSecretaria.Id, directorDeSecretaria.Rol, _expediente.Id, _expediente.Version, Ct);

        Assert.Empty(ajena.Valor.AccionesPermitidas);
        Assert.Equal([AccionDeTransicion.Tomar, AccionDeTransicion.Devolver], propia.Valor.AccionesPermitidas);
        Assert.True(tomado.EsExito);
        Assert.Equal(
            [AccionDeTransicion.Devolver, AccionDeTransicion.EnviarAAprobacion, AccionDeTransicion.Derivar],
            tomado.Valor.AccionesPermitidas);
        Assert.Equal(directorDeSecretaria.Id, _expediente.PersonaAsignadaId);
    }

    [Theory]
    [InlineData(Roles.MesaDePartes, "derivados")]
    [InlineData(Roles.ResponsableDeArea, "en_revision")]
    [InlineData(Roles.Director, "observados")]
    [InlineData(Roles.MesaDePartes, "otra")]
    public async Task Una_vista_que_no_corresponde_al_rol_responde_sin_permiso(string rol, string vista)
    {
        var actor = rol == Roles.MesaDePartes ? _mesa : rol == Roles.Director ? _director : _responsable;

        var bandeja = await _gestion.BandejaAsync(actor.Id, rol, vista, 1, Ct);

        Assert.Equal("sin_permiso", bandeja.Error!.Codigo);
        Assert.Null(_repositorio.UltimoFiltro);
    }

    [Fact]
    public async Task Quien_no_es_personal_de_la_institucion_no_tiene_bandeja()
    {
        var bandeja = await _gestion.BandejaAsync(Guid.NewGuid(), Roles.AdministradorDeInstitucion, "en_revision", 1, Ct);

        Assert.Equal("sin_permiso", bandeja.Error!.Codigo);
    }

    // Áreas de destino de la derivación (T392, enmienda 14, FR-236)

    [Theory]
    [InlineData(Roles.MesaDePartes)]
    [InlineData(Roles.ResponsableDeArea)]
    [InlineData(Roles.Director)]
    public async Task El_personal_de_gestion_recibe_las_areas_activas_de_destino(string rol)
    {
        var actor = rol == Roles.MesaDePartes ? _mesa : rol == Roles.Director ? _director : _responsable;
        _repositorio.Areas.AddRange([new AreaDeGestionVista(AreaDireccion, "Dirección"), new AreaDeGestionVista(AreaSecretaria, "Secretaría")]);

        var areas = await _gestion.AreasAsync(actor.Id, rol, Ct);

        Assert.True(areas.EsExito);
        Assert.Equal([AreaDireccion, AreaSecretaria], areas.Valor.Select(a => a.Id));
        Assert.Equal(["Dirección", "Secretaría"], areas.Valor.Select(a => a.Nombre));
    }

    [Fact]
    public async Task Las_areas_de_destino_marcan_si_alguien_las_atiende()
    {
        // Enmienda 19 (FR-293): Secretaría tiene responsable, Dirección director con esa área y Tesorería a nadie.
        _repositorio.Areas.AddRange([
            new AreaDeGestionVista(AreaDireccion, "Dirección"),
            new AreaDeGestionVista(AreaSecretaria, "Secretaría"),
            new AreaDeGestionVista(AreaTesoreria, "Tesorería"),
        ]);

        var areas = await _gestion.AreasAsync(_mesa.Id, _mesa.Rol, Ct);

        Assert.Equal([true, true, false], areas.Valor.Select(a => a.Atendida));
    }

    [Fact]
    public async Task Quien_no_es_personal_de_gestion_no_recibe_las_areas()
    {
        _repositorio.Areas.Add(new AreaDeGestionVista(AreaDireccion, "Dirección"));

        var areas = await _gestion.AreasAsync(Guid.NewGuid(), Roles.AdministradorDeInstitucion, Ct);

        Assert.Equal("sin_permiso", areas.Error!.Codigo);
        Assert.Equal(0, _repositorio.AreasConsultadas);
    }

    // Expediente de gestión y regla del propio expediente (FR-233, FR-240)

    [Fact]
    public async Task El_expediente_trae_las_acciones_permitidas_para_el_rol_y_el_estado()
    {
        var vista = await _gestion.ObtenerAsync(_mesa.Id, _mesa.Rol, _expediente.Id, Ct);

        Assert.True(vista.EsExito);
        Assert.Equal(
            [AccionDeTransicion.VerificarYDerivar, AccionDeTransicion.Observar],
            vista.Valor.AccionesPermitidas);
    }

    [Fact]
    public async Task Un_expediente_inexistente_responde_no_encontrado()
    {
        var vista = await _gestion.ObtenerAsync(_mesa.Id, _mesa.Rol, Guid.NewGuid(), Ct);

        Assert.Equal("no_encontrado", vista.Error!.Codigo);
    }

    [Theory]
    [InlineData("idx-solicitante")]
    [InlineData("idx-beneficiario")]
    public async Task Ver_o_mover_un_expediente_propio_responde_expediente_propio_y_queda_auditado(string dniIdx)
    {
        var propio = new ActorDeGestion(Guid.NewGuid(), Roles.MesaDePartes, AreaMesa, dniIdx);
        _repositorio.Agregar(propio);

        var vista = await _gestion.ObtenerAsync(propio.Id, propio.Rol, _expediente.Id, Ct);
        var derivar = await _gestion.VerificarYDerivarAsync(propio.Id, propio.Rol, _expediente.Id, TodoConforme(), Ct);

        Assert.Equal("expediente_propio", vista.Error!.Codigo);
        Assert.Equal("expediente_propio", derivar.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.EnRevision, _expediente.Estado);
        Assert.Empty(_repositorio.Movimientos);
        Assert.Equal([CatalogoDeAcciones.ExpedienteAccesoDenegadoPropio, CatalogoDeAcciones.ExpedienteAccesoDenegadoPropio], Acciones());
        Assert.All(_auditoria.Eventos, e => Assert.Equal(_expediente.Id, e.EntidadId));
        Assert.Equal(2, _repositorio.Guardados);
    }

    // Verificar y derivar (FR-235, FR-236, FR-266)

    [Fact]
    public async Task Verificar_y_derivar_guarda_la_hoja_de_ruta_las_filas_y_la_auditoria()
    {
        var resultado = await _gestion.VerificarYDerivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, TodoConforme(), Ct);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        Assert.Equal(EstadoDeExpediente.Derivado, resultado.Valor.Estado);
        Assert.Equal(2, resultado.Valor.Version);
        Assert.Equal([AccionDeMovimiento.Verificado, AccionDeMovimiento.Derivado], _repositorio.Movimientos.Select(m => m.Accion));
        Assert.Equal([1, 2], _repositorio.Movimientos.Select(m => m.Secuencia));
        Assert.Equal(Solicitud, Assert.Single(_repositorio.Verificaciones).RequisitoClave);
        Assert.Equal([CatalogoDeAcciones.ExpedienteVerificado, CatalogoDeAcciones.ExpedienteDerivado], Acciones());
        Assert.All(_auditoria.Eventos, e =>
        {
            Assert.Equal(_mesa.Id, e.ActorUsuarioId);
            Assert.Equal(Roles.MesaDePartes, e.ActorRol);
        });
    }

    [Fact]
    public async Task Un_desvio_con_motivo_se_audita_ademas_como_desvio()
    {
        var resultado = await _gestion.VerificarYDerivarAsync(
            _mesa.Id, _mesa.Rol, _expediente.Id, TodoConforme(area: AreaDireccion, motivoDesvio: "Revisar la deuda primero."), Ct);

        // Enmienda 19 (FR-293): el desvío va a Dirección, que tiene quien la atienda; Tesorería no tiene a nadie.
        Assert.True(resultado.EsExito);
        Assert.Contains(CatalogoDeAcciones.ExpedienteDesvio, Acciones());
        Assert.True(_repositorio.Movimientos.Single(m => m.Accion == AccionDeMovimiento.Derivado).EsDesvio);
    }

    [Fact]
    public async Task Derivar_a_un_area_sin_personal_responde_area_sin_personal_sin_guardar_nada()
    {
        // Enmienda 19 (FR-293): nadie con perfil activo de responsable de área ni de director atiende Tesorería.
        var resultado = await _gestion.VerificarYDerivarAsync(
            _mesa.Id, _mesa.Rol, _expediente.Id, TodoConforme(area: AreaTesoreria, motivoDesvio: "Revisar la deuda primero."), Ct);

        Assert.Equal("area_sin_personal", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.Conflicto, resultado.Error.Tipo);
        Assert.Empty(_repositorio.Movimientos);
        Assert.Equal(0, _repositorio.Guardados);
        Assert.Equal(EstadoDeExpediente.EnRevision, _expediente.Estado);
        Assert.Equal(1, _expediente.Version);
    }

    [Fact]
    public async Task Derivar_al_paso_sugerido_sin_personal_tambien_responde_area_sin_personal()
    {
        _repositorio.Actores.Remove((_responsable.Id, _responsable.Rol));

        var resultado = await _gestion.VerificarYDerivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, TodoConforme(), Ct);

        Assert.Equal("area_sin_personal", resultado.Error!.Codigo);
        Assert.Empty(_repositorio.Movimientos);
        Assert.Equal(AreaMesa, _expediente.AreaActualId);
    }

    [Fact]
    public async Task Con_un_requisito_no_conforme_responde_requisito_faltante_sin_guardar_nada()
    {
        var entrada = new EntradaVerificarYDerivar(1, [new FilaDeVerificacion(Solicitud, false)], null, null, null, null);

        var resultado = await _gestion.VerificarYDerivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, entrada, Ct);

        Assert.Equal("requisito_faltante", resultado.Error!.Codigo);
        Assert.Empty(_repositorio.Movimientos);
        Assert.Equal(0, _repositorio.Guardados);
    }

    [Fact]
    public async Task Con_una_version_distinta_de_la_vista_responde_conflicto_de_estado_y_lo_audita()
    {
        var resultado = await _gestion.VerificarYDerivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, TodoConforme(version: 7), Ct);

        Assert.Equal("conflicto_de_estado", resultado.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.EnRevision, _expediente.Estado);
        Assert.Empty(_repositorio.Movimientos);
        Assert.Equal([CatalogoDeAcciones.ExpedienteConflictoDeEstado], Acciones());
    }

    [Fact]
    public async Task Si_otra_solicitud_guarda_primero_responde_conflicto_de_estado_sin_hoja_de_ruta_y_lo_audita()
    {
        _repositorio.OtraSolicitudGanaLaCarrera = true;

        var resultado = await _gestion.VerificarYDerivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, TodoConforme(), Ct);

        Assert.Equal("conflicto_de_estado", resultado.Error!.Codigo);
        Assert.Empty(_repositorio.Movimientos);
        Assert.Equal(CatalogoDeAcciones.ExpedienteConflictoDeEstado, Acciones()[^1]);
        Assert.Equal(2, _repositorio.Guardados);
    }

    [Fact]
    public async Task Una_transicion_no_permitida_responde_409_y_se_audita_como_rechazada()
    {
        var resultado = await _gestion.TomarAsync(_responsable.Id, _responsable.Rol, _expediente.Id, 1, Ct);

        Assert.Equal("transicion_no_permitida", resultado.Error!.Codigo);
        Assert.Equal([CatalogoDeAcciones.ExpedienteTransicionRechazada], Acciones());
        Assert.Equal(1, _repositorio.Guardados);
    }

    // Observar (FR-231, FR-243, FR-263)

    [Fact]
    public async Task Observar_usa_el_plazo_de_la_institucion_guarda_la_observacion_y_avisa_al_solicitante()
    {
        _repositorio.PlazoSubsanacionDias = 3;

        var resultado = await _gestion.ObservarAsync(
            _mesa.Id, _mesa.Rol, _expediente.Id, new EntradaObservar(1, "La solicitud no está firmada.", [Solicitud]), Ct);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        Assert.Equal(EstadoDeExpediente.Observado, _expediente.Estado);
        var observacion = Assert.Single(_repositorio.Observaciones);
        Assert.Equal(new DateTimeOffset(2026, 9, 7, 22, 0, 0, TimeSpan.Zero), observacion.PlazoSubsanacionHasta); // 3, 4 y 7
        Assert.Equal([AccionDeMovimiento.Observado, AccionDeMovimiento.PlazoSuspendido], _repositorio.Movimientos.Select(m => m.Accion));
        Assert.Equal(
            [CatalogoDeAcciones.ExpedienteObservado, CatalogoDeAcciones.NotificacionDepositada, CatalogoDeAcciones.ConstanciaEmitida], Acciones());

        var aviso = Assert.Single(_bandeja.Mensajes, m => m.Canal == CanalDeMensaje.Correo);
        Assert.Equal(PlantillasDeGestion.ExpedienteObservado, aviso.Plantilla);
        Assert.Equal("rosa@ejemplo.pe", aviso.Destinatario);
        Assert.Equal("2026-000007", aviso.Parametros["numero"]);
        Assert.DoesNotContain("no está firmada", string.Join(' ', aviso.Parametros.Values), StringComparison.Ordinal);
    }

    // La observación se notifica en la casilla (T406, enmienda 20, FR-249, FR-294, PA-12)

    [Fact]
    public async Task Observar_deposita_la_notificacion_con_su_constancia_en_el_mismo_guardado()
    {
        var resultado = await _gestion.ObservarAsync(
            _mesa.Id, _mesa.Rol, _expediente.Id, new EntradaObservar(1, "La solicitud no está firmada.", [Solicitud]), Ct);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        Assert.Equal(1, _repositorio.Guardados);
        var observacion = Assert.Single(_repositorio.Observaciones);
        var notificacion = Assert.Single(_repositorio.Notificaciones);
        Assert.Equal(TipoDeNotificacion.Observacion, notificacion.Tipo);
        Assert.Equal(_casilla, notificacion.CasillaId);
        Assert.Equal(observacion.Id, notificacion.ObservacionId);
        Assert.Equal("Observación del expediente 2026-000007", notificacion.Titulo);
        Assert.Equal(Ahora, notificacion.DepositadaEn);
        Assert.Equal(Ahora, notificacion.SurteEfectoEn); // miércoles a las 10:00, dentro del horario

        var constancia = Assert.Single(_repositorio.Constancias);
        Assert.Equal(TipoDeConstancia.Notificacion, constancia.Tipo);
        Assert.Equal("ABCD1234EFGH", constancia.Codigo);
        Assert.Equal(notificacion.Id, constancia.ReferenciaId);
        Assert.Equal(_expediente.Id, constancia.ExpedienteId);
        Assert.Equal(Ahora, constancia.EmitidaEn);
        var contenido = new ContenidoDeConstancia(TipoDeConstancia.Notificacion, NumeroDeExpediente.Crear(2026, 7), Ahora, Institucion,
            "Constancia de estudios", null, "ABCD1234EFGH", Ahora);
        Assert.Equal(contenido.Huella(), constancia.ContenidoHash);

        var depositada = Assert.Single(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.NotificacionDepositada);
        Assert.Equal(notificacion.Id, depositada.EntidadId);
        Assert.Equal(_mesa.Id, depositada.ActorUsuarioId);
        var emitida = Assert.Single(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.ConstanciaEmitida);
        Assert.Equal(constancia.Id, emitida.EntidadId);
    }

    [Fact]
    public async Task Observar_avisa_por_correo_y_por_sms_con_el_numero_y_la_fecha_de_efecto_sin_el_motivo()
    {
        // Viernes 04/09 a las 18:00 en Lima, fuera del horario: surte efecto el lunes 07/09 a las 8:00.
        _reloj.AhoraUtc = new DateTimeOffset(2026, 9, 4, 23, 0, 0, TimeSpan.Zero);

        var resultado = await _gestion.ObservarAsync(
            _mesa.Id, _mesa.Rol, _expediente.Id, new EntradaObservar(1, "La solicitud no está firmada.", [Solicitud]), Ct);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        Assert.Equal(new DateTimeOffset(2026, 9, 7, 13, 0, 0, TimeSpan.Zero), Assert.Single(_repositorio.Notificaciones).SurteEfectoEn);
        Assert.Equal(new DateTimeOffset(2026, 9, 9, 22, 0, 0, TimeSpan.Zero), Assert.Single(_repositorio.Observaciones).PlazoSubsanacionHasta);
        Assert.Equal([CanalDeMensaje.Correo, CanalDeMensaje.Sms], _bandeja.Mensajes.Select(m => m.Canal));
        Assert.Equal(["rosa@ejemplo.pe", "987654321"], _bandeja.Mensajes.Select(m => m.Destinatario));
        foreach (var mensaje in _bandeja.Mensajes)
        {
            Assert.Equal(PlantillasDeGestion.ExpedienteObservado, mensaje.Plantilla);
            Assert.Equal("2026-000007", mensaje.Parametros["numero"]);
            Assert.Equal("07/09/2026 8:00 a. m.", mensaje.Parametros["surte_efecto"]);
            Assert.DoesNotContain("no está firmada", string.Join(' ', mensaje.Parametros.Values), StringComparison.Ordinal);
        }

        // T408: los avisos se publican después de guardar, como en la presentación y los pagos (IBandejaDeSalida).
        Assert.Equal(1, _bandeja.Publicaciones);
    }

    /// <summary>El servicio con el canal SMS indicado (enmienda 30) y los mismos dobles de la prueba.</summary>
    private ServicioDeGestion Gestion(OpcionesDeMensajeria mensajeria)
        => new(_repositorio, _almacen, new CalendarioFalso(), _bandeja, _auditoria, new ContextoDePresentacionFalso(Institucion), _reloj,
            new GeneradorDeCodigosFalso(), mensajeria);

    [Fact]
    public async Task Con_el_canal_SMS_apagado_la_observacion_se_avisa_solo_por_correo_y_la_notificacion_queda_sin_SMS()
    {
        var resultado = await Gestion(OpcionesDeMensajeria.Apagado).ObservarAsync(
            _mesa.Id, _mesa.Rol, _expediente.Id, new EntradaObservar(1, "La solicitud no está firmada.", [Solicitud]), Ct);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        Assert.Equal(CanalDeMensaje.Correo, Assert.Single(_bandeja.Mensajes).Canal);
        var notificacion = Assert.Single(_repositorio.Notificaciones);
        Assert.NotNull(notificacion.MensajeCorreoId);
        Assert.Null(notificacion.MensajeSmsId);
    }

    [Fact]
    public async Task Sin_celular_la_observacion_solo_se_avisa_por_correo()
    {
        _repositorio.Agregar(_repositorio.Expedientes[_expediente.Id] with { CelularDelSolicitante = null });

        await _gestion.ObservarAsync(
            _mesa.Id, _mesa.Rol, _expediente.Id, new EntradaObservar(1, "La solicitud no está firmada.", [Solicitud]), Ct);

        Assert.Equal(CanalDeMensaje.Correo, Assert.Single(_bandeja.Mensajes).Canal);
        Assert.Single(_repositorio.Notificaciones);
    }

    [Fact]
    public async Task Si_otra_solicitud_gana_la_version_al_observar_no_queda_ni_la_notificacion_ni_la_constancia()
    {
        _repositorio.OtraSolicitudGanaLaCarrera = true;

        var resultado = await _gestion.ObservarAsync(
            _mesa.Id, _mesa.Rol, _expediente.Id, new EntradaObservar(1, "La solicitud no está firmada.", [Solicitud]), Ct);

        Assert.Equal("conflicto_de_estado", resultado.Error!.Codigo);
        Assert.Empty(_repositorio.Observaciones);
        Assert.Empty(_repositorio.Notificaciones);
        Assert.Empty(_repositorio.Constancias);
        Assert.Equal(0, _bandeja.Publicaciones); // no se guardó nada: no se publica ningún aviso
    }

    [Fact]
    public async Task La_vista_del_personal_trae_cuando_surte_efecto_la_observacion_vigente()
    {
        _reloj.AhoraUtc = new DateTimeOffset(2026, 9, 4, 23, 0, 0, TimeSpan.Zero);
        await _gestion.ObservarAsync(
            _mesa.Id, _mesa.Rol, _expediente.Id, new EntradaObservar(1, "La solicitud no está firmada.", [Solicitud]), Ct);

        var vista = await _gestion.ObtenerAsync(_mesa.Id, _mesa.Rol, _expediente.Id, Ct);

        Assert.Equal(new DateTimeOffset(2026, 9, 7, 13, 0, 0, TimeSpan.Zero), vista.Valor.Observacion!.SurteEfectoEn);
    }

    // La observación vigente y el plazo de subsanación en la vista del personal (T395, enmienda 17, FR-231)

    [Fact]
    public async Task La_vista_de_un_observado_trae_la_observacion_con_el_texto_de_los_requisitos_y_el_plazo_de_la_institucion()
    {
        _repositorio.PlazoSubsanacionDias = 3;
        await _gestion.ObservarAsync(
            _mesa.Id, _mesa.Rol, _expediente.Id, new EntradaObservar(1, "La solicitud no está firmada.", [Solicitud]), Ct);

        var vista = await _gestion.ObtenerAsync(_mesa.Id, _mesa.Rol, _expediente.Id, Ct);

        Assert.True(vista.EsExito, vista.Error?.Codigo);
        var observacion = vista.Valor.Observacion;
        Assert.NotNull(observacion);
        Assert.Equal("La solicitud no está firmada.", observacion.Motivo);
        Assert.Equal(["Solicitud dirigida al director"], observacion.Requisitos);
        Assert.Equal(new DateTimeOffset(2026, 9, 7, 22, 0, 0, TimeSpan.Zero), observacion.SubsanarHasta);
        Assert.False(observacion.Vencida);
        Assert.Equal(3, vista.Valor.PlazoSubsanacionDias);
    }

    [Fact]
    public async Task La_observacion_de_la_vista_queda_vencida_despues_del_limite_para_subsanar()
    {
        await _gestion.ObservarAsync(
            _mesa.Id, _mesa.Rol, _expediente.Id, new EntradaObservar(1, "La solicitud no está firmada.", [Solicitud]), Ct);
        var limite = _repositorio.Observaciones.Single().PlazoSubsanacionHasta;

        _reloj.AhoraUtc = limite.AddMinutes(1);
        var vista = await _gestion.ObtenerAsync(_mesa.Id, _mesa.Rol, _expediente.Id, Ct);

        Assert.True(vista.Valor.Observacion!.Vencida);
    }

    [Fact]
    public async Task La_vista_de_un_expediente_que_no_esta_observado_no_trae_observacion_y_si_el_plazo_de_la_institucion()
    {
        _repositorio.PlazoSubsanacionDias = 4;

        var vista = await _gestion.ObtenerAsync(_mesa.Id, _mesa.Rol, _expediente.Id, Ct);

        Assert.True(vista.EsExito, vista.Error?.Codigo);
        Assert.Null(vista.Valor.Observacion);
        Assert.Equal(4, vista.Valor.PlazoSubsanacionDias);
    }

    // Tomar, devolver, respuesta y aprobación (FR-234, FR-239)

    [Fact]
    public async Task El_responsable_toma_el_expediente_de_su_area()
    {
        await DerivarASecretariaAsync();

        var resultado = await _gestion.TomarAsync(_responsable.Id, _responsable.Rol, _expediente.Id, 2, Ct);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        Assert.Equal(EstadoDeExpediente.EnAtencion, _expediente.Estado);
        Assert.Equal(_responsable.Id, _expediente.PersonaAsignadaId);
        Assert.Equal(CatalogoDeAcciones.ExpedienteTomado, Acciones()[^1]);
    }

    [Fact]
    public async Task Devolver_usa_la_hoja_de_ruta_guardada_para_volver_a_mesa_de_partes()
    {
        await DerivarASecretariaAsync();

        var resultado = await _gestion.DevolverAsync(
            _responsable.Id, _responsable.Rol, _expediente.Id, new EntradaConMotivo(2, "No corresponde a esta área."), Ct);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        Assert.Equal(EstadoDeExpediente.EnRevision, _expediente.Estado);
        Assert.Equal(AreaMesa, _expediente.AreaActualId);
        Assert.Equal(3, _repositorio.Movimientos[^1].Secuencia);
        Assert.Equal(CatalogoDeAcciones.ExpedienteDevuelto, Acciones()[^1]);
    }

    [Fact]
    public async Task La_persona_asignada_adjunta_la_respuesta_en_PDF_cifrada_en_el_almacen()
    {
        await TomarAsync();

        var adjunto = await _gestion.AdjuntarRespuestaAsync(
            _responsable.Id, _responsable.Rol, _expediente.Id, "respuesta.pdf", Pdf(), _expediente.Version, Ct);

        Assert.True(adjunto.EsExito, adjunto.Error?.Codigo);
        Assert.Equal(RolDeAdjunto.Respuesta, adjunto.Valor.Rol);
        Assert.Equal("respuesta.pdf", adjunto.Valor.Nombre);
        var guardado = Assert.Single(_repositorio.Adjuntos);
        Assert.Equal(_expediente.Id, guardado.ExpedienteId);
        Assert.Null(guardado.BorradorId);
        Assert.Equal(ReglasDeDocumentos.Huella(Pdf()), guardado.Sha256);
        Assert.Equal(Pdf(), _almacen.Objetos[guardado.ClaveObjeto]);
        Assert.StartsWith($"instituciones/{Institucion:D}/expedientes/{_expediente.Id:D}/", guardado.ClaveObjeto, StringComparison.Ordinal);
        Assert.Equal(CatalogoDeAcciones.AdjuntoSubido, Acciones()[^1]);
    }

    [Fact]
    public async Task La_respuesta_solo_se_acepta_en_PDF()
    {
        await TomarAsync();
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00];

        var adjunto = await _gestion.AdjuntarRespuestaAsync(
            _responsable.Id, _responsable.Rol, _expediente.Id, "respuesta.png", png, null, Ct);

        Assert.Equal("archivo_no_permitido", adjunto.Error!.Codigo);
        Assert.Empty(_repositorio.Adjuntos);
        Assert.Empty(_almacen.Objetos);
    }

    [Fact]
    public async Task Solo_la_persona_asignada_y_en_atencion_adjunta_la_respuesta()
    {
        await DerivarASecretariaAsync();

        var sinTomar = await _gestion.AdjuntarRespuestaAsync(
            _responsable.Id, _responsable.Rol, _expediente.Id, "respuesta.pdf", Pdf(), null, Ct);

        Assert.Equal("transicion_no_permitida", sinTomar.Error!.Codigo);
        Assert.Empty(_almacen.Objetos);
    }

    [Fact]
    public async Task Enviar_a_aprobacion_exige_la_respuesta_y_despues_pasa_a_para_aprobacion()
    {
        await TomarAsync();

        var sinRespuesta = await _gestion.EnviarAAprobacionAsync(_responsable.Id, _responsable.Rol, _expediente.Id, 3, Ct);
        Assert.Equal("documento_de_respuesta_requerido", sinRespuesta.Error!.Codigo);

        await _gestion.AdjuntarRespuestaAsync(_responsable.Id, _responsable.Rol, _expediente.Id, "respuesta.pdf", Pdf(), 3, Ct);
        var enviado = await _gestion.EnviarAAprobacionAsync(_responsable.Id, _responsable.Rol, _expediente.Id, 3, Ct);

        Assert.True(enviado.EsExito, enviado.Error?.Codigo);
        Assert.Equal(EstadoDeExpediente.ParaAprobacion, _expediente.Estado);
        Assert.Equal(AccionDeMovimiento.EnviadoAAprobacion, _repositorio.Movimientos[^1].Accion);
    }

    [Fact]
    public async Task Enviar_a_aprobacion_queda_auditado_una_vez_y_solo_cuando_se_guarda()
    {
        await TomarAsync();

        // Sin respuesta no hay movimiento: tampoco auditoría de envío.
        await _gestion.EnviarAAprobacionAsync(_responsable.Id, _responsable.Rol, _expediente.Id, 3, Ct);
        Assert.DoesNotContain(CatalogoDeAcciones.ExpedienteEnviadoAAprobacion, Acciones());

        await _gestion.AdjuntarRespuestaAsync(_responsable.Id, _responsable.Rol, _expediente.Id, "respuesta.pdf", Pdf(), 3, Ct);
        var guardadosAntes = _repositorio.Guardados;
        await _gestion.EnviarAAprobacionAsync(_responsable.Id, _responsable.Rol, _expediente.Id, 3, Ct);

        var evento = Assert.Single(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.ExpedienteEnviadoAAprobacion);
        Assert.Equal(ResultadoDeAuditoria.Exito, evento.Resultado);
        Assert.Equal(_responsable.Id, evento.ActorUsuarioId);
        Assert.Equal(_responsable.Rol, evento.ActorRol);
        Assert.Equal(_expediente.Id, evento.EntidadId);
        Assert.Equal(guardadosAntes + 1, _repositorio.Guardados);
    }

    // Archivar como no presentado (FR-231)

    [Fact]
    public async Task Un_observado_con_la_subsanacion_vencida_se_archiva_como_no_presentado()
    {
        await _gestion.ObservarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, new EntradaObservar(1, "Falta la firma.", [Solicitud]), Ct);
        _reloj.AhoraUtc = new DateTimeOffset(2026, 9, 8, 14, 0, 0, TimeSpan.Zero); // martes 08/09: venció el viernes 04/09

        var resultado = await _gestion.ArchivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, new EntradaConMotivo(2, "No subsanó en el plazo."), Ct);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        Assert.Equal(EstadoDeExpediente.Archivado, _expediente.Estado);
        Assert.Equal(CatalogoDeAcciones.ExpedienteArchivado, Acciones()[^1]);
    }

    [Fact]
    public async Task Un_observado_aun_en_plazo_no_se_archiva()
    {
        await _gestion.ObservarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, new EntradaObservar(1, "Falta la firma.", [Solicitud]), Ct);

        var resultado = await _gestion.ArchivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, new EntradaConMotivo(2, "No subsanó en el plazo."), Ct);

        Assert.Equal("transicion_no_permitida", resultado.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.Observado, _expediente.Estado);
    }
}
