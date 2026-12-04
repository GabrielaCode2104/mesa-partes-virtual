using MesaPartes.Application.Administracion;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Presentacion;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Presentacion;

/// <summary>
/// T240 (FR-207 a FR-215, FR-260, FR-261, FR-268 a FR-273): casos de uso de la presentación con puertos en memoria. Fallan hasta
/// que T249 cree <see cref="ServicioDePresentacion"/> y sus puertos.
/// </summary>
public sealed class PresentacionTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero); // martes 10:00 en Lima
    private static readonly byte[] Pdf = "%PDF-1.7 solicitud firmada"u8.ToArray();

    private readonly RepositorioDePresentacionFalso _repositorio = new();
    private readonly AlmacenDeDocumentosFalso _almacen = new();
    private readonly CalendarioFalso _calendario = new();
    private readonly BandejaFalsa _bandeja = new();
    private readonly AuditoriaDePresentacionFalsa _auditoria = new();
    private readonly ServicioDePresentacion _servicio;
    private readonly SolicitanteDePresentacion _solicitante = new(Guid.NewGuid(), "40123456", "Rosa Quispe Ramos", "rosa@ejemplo.pe");
    private readonly Tramite _gratuito;
    private readonly Tramite _conCosto;

    public PresentacionTests()
    {
        _servicio = new ServicioDePresentacion(
            _repositorio, _almacen, new GeneradorDeCodigosFalso(), _calendario, _bandeja, _auditoria,
            new ContextoDePresentacionFalso(Institucion), new RelojDePresentacion(Ahora));
        _repositorio.Agregar(_solicitante);
        _gratuito = NuevoTramite("Constancia de estudios", 0m);
        _conCosto = NuevoTramite("Certificado de estudios", 15m);
    }

    private Tramite NuevoTramite(string nombre, decimal costo)
    {
        var area = Guid.NewGuid();
        var tramite = Tramite.Crear(
            Institucion, nombre, "Documento de prueba.", Dinero.Crear(costo).Valor, 3, area,
            [
                new NuevoRequisito("Solicitud firmada", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre),
                new NuevoRequisito("Carta poder simple", true, ModalidadDeRequisito.Adjuntar, "Carta poder", CondicionDeRequisito.RepresentanteNoPadreMadre),
                new NuevoRequisito("No tener deudas", true, ModalidadDeRequisito.Declarar, null, CondicionDeRequisito.Siempre),
                new NuevoRequisito("Foto", false, ModalidadDeRequisito.Adjuntar, "Foto", CondicionDeRequisito.Siempre),
            ],
            [new NuevoPaso(area, AccionDePaso.RevisarRequisitos)]).Valor;
        Assert.True(tramite.Activar(institucionTieneHorario: true).EsExito);
        _repositorio.Agregar(tramite);
        return tramite;
    }

    private static EntradaDeBorrador ParaMi(Guid tramite)
        => new(tramite, ParaQuien.Propio, new CondicionPropia(SituacionDelBeneficiario.Exalumno, null, 2019), null, null);

    private static EntradaDeBorrador EnRepresentacion(Guid tramite, string relacion, string dni = "71234567")
        => new(tramite, ParaQuien.Representacion, null,
            new PersonaBeneficiaria("Luis Quispe Ramos", dni, SituacionDelBeneficiario.Estudiante, "3.º de secundaria", null), relacion);

    private async Task<BorradorVista> CrearAsync(EntradaDeBorrador entrada)
    {
        var borrador = await _servicio.CrearBorradorAsync(_solicitante.Id, entrada, CancellationToken.None);
        Assert.True(borrador.EsExito, borrador.Error?.Codigo);
        return borrador.Valor;
    }

    private async Task<AdjuntoVista> SubirAsync(BorradorVista borrador, string textoDelRequisito, byte[]? contenido = null)
    {
        var requisito = borrador.Requisitos.Single(r => r.Texto == textoDelRequisito).Id;
        var adjunto = await _servicio.SubirAdjuntoAsync(_solicitante.Id, borrador.Id, requisito, "archivo.pdf", contenido ?? Pdf, CancellationToken.None);
        Assert.True(adjunto.EsExito, adjunto.Error?.Codigo);
        return adjunto.Valor;
    }

    private Task<Resultado<EnvioDeBorrador>> EnviarAsync(BorradorVista borrador, Guid? clave = null, bool declaracion = true)
        => _servicio.EnviarAsync(_solicitante.Id, borrador.Id, clave ?? Guid.NewGuid(), declaracion, "203.0.113.5", CancellationToken.None);

    // ---------- borrador ----------

    [Fact]
    public async Task Para_mi_crea_el_borrador_sin_pedir_la_carta_poder_y_con_los_requisitos_en_el_orden_de_la_institucion()
    {
        var borrador = await CrearAsync(ParaMi(_gratuito.Id));

        Assert.Equal(ParaQuien.Propio, borrador.ParaQuien);
        Assert.Equal(RelacionConElBeneficiario.Propio, borrador.Relacion);
        Assert.Equal(["Solicitud firmada", "No tener deudas", "Foto"], borrador.Requisitos.Select(r => r.Texto));
        Assert.Equal(Ahora.AddHours(24), borrador.ExpiraEn);
        Assert.Equal("Constancia de estudios", borrador.Tramite.Nombre);
        Assert.Single(_repositorio.Borradores);
        Assert.Null(_repositorio.Borradores[0].BeneficiarioDniEnClaro);
    }

    [Theory]
    [InlineData(RelacionConElBeneficiario.Apoderado, true)]
    [InlineData(RelacionConElBeneficiario.Madre, false)]
    [InlineData(RelacionConElBeneficiario.Padre, false)]
    public async Task En_representacion_la_carta_poder_se_pide_solo_al_apoderado(string relacion, bool pideCartaPoder)
    {
        var borrador = await CrearAsync(EnRepresentacion(_gratuito.Id, relacion));

        Assert.Equal(relacion, borrador.Relacion);
        Assert.Equal(pideCartaPoder, borrador.Requisitos.Any(r => r.Texto == "Carta poder simple"));
        Assert.Equal("71234567", _repositorio.Borradores[0].BeneficiarioDniEnClaro);
    }

    [Fact]
    public async Task En_representacion_el_dni_del_estudiante_no_puede_ser_el_del_solicitante()
    {
        var resultado = await _servicio.CrearBorradorAsync(
            _solicitante.Id, EnRepresentacion(_gratuito.Id, RelacionConElBeneficiario.Madre, _solicitante.Dni), CancellationToken.None);

        Assert.Equal("dni_igual_al_solicitante", resultado.Error?.Codigo);
        Assert.Empty(_repositorio.Borradores);
    }

    [Theory]
    [InlineData("7123456", RelacionConElBeneficiario.Madre)]
    [InlineData("71234567", null)]
    [InlineData("71234567", "tio")]
    public async Task Un_beneficiario_con_dni_invalido_o_sin_relacion_valida_no_crea_el_borrador(string dni, string? relacion)
    {
        var entrada = EnRepresentacion(_gratuito.Id, RelacionConElBeneficiario.Madre, dni) with { Relacion = relacion };

        var resultado = await _servicio.CrearBorradorAsync(_solicitante.Id, entrada, CancellationToken.None);

        Assert.Equal("beneficiario_invalido", resultado.Error?.Codigo);
        Assert.Empty(_repositorio.Borradores);
    }

    [Fact]
    public async Task Para_mi_sin_indicar_la_condicion_o_en_representacion_sin_datos_del_estudiante_es_beneficiario_invalido()
    {
        var sinCondicion = await _servicio.CrearBorradorAsync(_solicitante.Id, ParaMi(_gratuito.Id) with { CondicionPropia = null }, CancellationToken.None);
        var sinEstudiante = await _servicio.CrearBorradorAsync(
            _solicitante.Id, EnRepresentacion(_gratuito.Id, RelacionConElBeneficiario.Padre) with { Beneficiario = null }, CancellationToken.None);
        var otroModo = await _servicio.CrearBorradorAsync(_solicitante.Id, ParaMi(_gratuito.Id) with { ParaQuien = "otro" }, CancellationToken.None);

        Assert.Equal("beneficiario_invalido", sinCondicion.Error?.Codigo);
        Assert.Equal("beneficiario_invalido", sinEstudiante.Error?.Codigo);
        Assert.Equal("beneficiario_invalido", otroModo.Error?.Codigo);
    }

    [Fact]
    public async Task Un_tramite_inactivo_o_inexistente_no_esta_disponible()
    {
        _conCosto.Desactivar();

        var inactivo = await _servicio.CrearBorradorAsync(_solicitante.Id, ParaMi(_conCosto.Id), CancellationToken.None);
        var inexistente = await _servicio.CrearBorradorAsync(_solicitante.Id, ParaMi(Guid.NewGuid()), CancellationToken.None);

        Assert.Equal("tramite_no_disponible", inactivo.Error?.Codigo);
        Assert.Equal("tramite_no_disponible", inexistente.Error?.Codigo);
    }

    [Fact]
    public async Task Sin_horario_o_con_la_institucion_desactivada_no_se_crea_el_borrador()
    {
        _calendario.Calendario = CalendarioDeLaInstitucion.SinConfigurar;
        var sinHorario = await _servicio.CrearBorradorAsync(_solicitante.Id, ParaMi(_gratuito.Id), CancellationToken.None);

        _repositorio.InstitucionActiva = false;
        var desactivada = await _servicio.CrearBorradorAsync(_solicitante.Id, ParaMi(_gratuito.Id), CancellationToken.None);

        Assert.Equal("horario_requerido", sinHorario.Error?.Codigo);
        Assert.Equal("institucion_no_disponible", desactivada.Error?.Codigo);
        Assert.Equal(TipoDeError.Prohibido, desactivada.Error?.Tipo);
        Assert.Empty(_repositorio.Borradores);
    }

    [Fact]
    public async Task El_borrador_de_otro_solicitante_o_vencido_no_se_encuentra()
    {
        var borrador = await CrearAsync(ParaMi(_gratuito.Id));

        var ajeno = await _servicio.ObtenerBorradorAsync(Guid.NewGuid(), borrador.Id, CancellationToken.None);
        var propio = await _servicio.ObtenerBorradorAsync(_solicitante.Id, borrador.Id, CancellationToken.None);
        _repositorio.Borradores[0].ExpiraEn = Ahora;
        var vencido = await _servicio.ObtenerBorradorAsync(_solicitante.Id, borrador.Id, CancellationToken.None);

        Assert.Equal("no_encontrado", ajeno.Error?.Codigo);
        Assert.True(propio.EsExito);
        Assert.Equal("no_encontrado", vencido.Error?.Codigo);
    }

    [Fact]
    public async Task Pedir_un_borrador_ya_enviado_por_la_misma_persona_responde_borrador_ya_enviado_con_el_expediente()
    {
        // T371 (enmienda 9, FR-285): volver atrás después de enviar.
        var borrador = await CrearAsync(ParaMi(_gratuito.Id));
        await SubirAsync(borrador, "Solicitud firmada");
        var envio = await EnviarAsync(borrador);
        Assert.True(envio.EsExito, envio.Error?.Codigo);

        var propio = await _servicio.ObtenerBorradorAsync(_solicitante.Id, borrador.Id, CancellationToken.None);
        var ajeno = await _servicio.ObtenerBorradorAsync(Guid.NewGuid(), borrador.Id, CancellationToken.None);

        Assert.Equal("borrador_ya_enviado", propio.Error?.Codigo);
        Assert.Equal(TipoDeError.Conflicto, propio.Error?.Tipo);
        Assert.Equal(envio.Valor.Expediente.Id, propio.Error!.Extensiones!["expedienteId"]);
        Assert.Equal(envio.Valor.Expediente.Numero, propio.Error.Extensiones["numero"]);
        Assert.Equal(borrador.Id, _repositorio.Presentaciones.Single().Expediente.BorradorOrigenId);
        Assert.Equal("no_encontrado", ajeno.Error?.Codigo);
    }

    // ---------- adjuntos ----------

    [Fact]
    public async Task Subir_un_documento_lo_guarda_en_el_almacen_con_su_huella_y_lo_lista_en_el_borrador()
    {
        var borrador = await CrearAsync(ParaMi(_gratuito.Id));

        var adjunto = await SubirAsync(borrador, "Solicitud firmada");

        var guardado = Assert.Single(_repositorio.Adjuntos);
        Assert.Equal(Pdf, _almacen.Objetos[guardado.ClaveObjeto]);
        Assert.Equal("pdf", adjunto.TipoContenido);
        Assert.Equal(Pdf.Length, adjunto.TamanoBytes);
        Assert.Equal(ReglasDeDocumentos.Huella(Pdf), adjunto.Sha256);
        Assert.Equal("archivo.pdf", adjunto.Nombre);
        Assert.Contains(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.AdjuntoSubido && e.EntidadId == adjunto.Id);
        var leido = await _servicio.ObtenerBorradorAsync(_solicitante.Id, borrador.Id, CancellationToken.None);
        Assert.Equal(adjunto.Id, Assert.Single(leido.Valor.Adjuntos).Id);
    }

    [Fact]
    public async Task Un_archivo_que_no_es_PDF_JPG_ni_PNG_se_rechaza_sin_guardar_nada()
    {
        var borrador = await CrearAsync(ParaMi(_gratuito.Id));
        var requisito = borrador.Requisitos[0].Id;

        var resultado = await _servicio.SubirAdjuntoAsync(
            _solicitante.Id, borrador.Id, requisito, "virus.pdf", "MZ ejecutable"u8.ToArray(), CancellationToken.None);

        Assert.Equal("archivo_no_permitido", resultado.Error?.Codigo);
        Assert.Empty(_almacen.Objetos);
        Assert.Empty(_repositorio.Adjuntos);
        Assert.Contains(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.AdjuntoRechazado && e.Motivo == "archivo_no_permitido");
    }

    [Fact]
    public async Task El_undecimo_archivo_supera_el_limite_por_expediente()
    {
        var borrador = await CrearAsync(ParaMi(_gratuito.Id));
        for (var i = 0; i < ReglasDeDocumentos.ArchivosMaximosPorExpediente; i++)
        {
            await SubirAsync(borrador, "Foto");
        }

        var resultado = await _servicio.SubirAdjuntoAsync(
            _solicitante.Id, borrador.Id, borrador.Requisitos[0].Id, "otro.pdf", Pdf, CancellationToken.None);

        Assert.Equal("limite_de_archivos", resultado.Error?.Codigo);
        Assert.Equal(ReglasDeDocumentos.ArchivosMaximosPorExpediente, _repositorio.Adjuntos.Count);
    }

    [Fact]
    public async Task Un_requisito_que_no_corresponde_o_que_no_es_de_adjuntar_se_rechaza()
    {
        var borrador = await CrearAsync(ParaMi(_gratuito.Id)); // para mí: la carta poder no corresponde
        var cartaPoder = _gratuito.Requisitos.Single(r => r.Texto == "Carta poder simple").Id;
        var declarar = _gratuito.Requisitos.Single(r => r.Texto == "No tener deudas").Id;

        var noCorresponde = await _servicio.SubirAdjuntoAsync(_solicitante.Id, borrador.Id, cartaPoder, "carta.pdf", Pdf, CancellationToken.None);
        var deDeclarar = await _servicio.SubirAdjuntoAsync(_solicitante.Id, borrador.Id, declarar, "carta.pdf", Pdf, CancellationToken.None);

        Assert.Equal("validacion", noCorresponde.Error?.Codigo);
        Assert.Equal("validacion", deDeclarar.Error?.Codigo);
        Assert.Empty(_almacen.Objetos);
    }

    [Fact]
    public async Task Quitar_un_documento_lo_elimina_del_borrador_y_del_almacen()
    {
        var borrador = await CrearAsync(ParaMi(_gratuito.Id));
        var adjunto = await SubirAsync(borrador, "Solicitud firmada");

        var resultado = await _servicio.QuitarAdjuntoAsync(_solicitante.Id, borrador.Id, adjunto.Id, CancellationToken.None);
        var otraVez = await _servicio.QuitarAdjuntoAsync(_solicitante.Id, borrador.Id, adjunto.Id, CancellationToken.None);

        Assert.True(resultado.EsExito);
        Assert.Empty(_repositorio.Adjuntos);
        Assert.Empty(_almacen.Objetos);
        Assert.Equal("no_encontrado", otraVez.Error?.Codigo);
    }

    // ---------- envío ----------

    [Fact]
    public async Task Un_tramite_gratuito_queda_en_revision_con_el_plazo_corriendo_numero_y_constancia()
    {
        var borrador = await CrearAsync(EnRepresentacion(_gratuito.Id, RelacionConElBeneficiario.Madre));
        var adjunto = await SubirAsync(borrador, "Solicitud firmada");

        var envio = await EnviarAsync(borrador);

        Assert.True(envio.EsExito, envio.Error?.Codigo);
        Assert.False(envio.Valor.YaExistia);
        var presentado = envio.Valor.Expediente;
        Assert.Equal("2026-000001", presentado.Numero);
        Assert.Equal(EstadoDeExpediente.EnRevision, presentado.Estado);
        Assert.False(presentado.DebePagar);
        var (expediente, constancia) = Assert.Single(_repositorio.Presentaciones);
        Assert.NotNull(expediente.VenceEn);
        Assert.Equal(constancia.Id, presentado.ConstanciaId);
        Assert.Equal(TipoDeConstancia.Presentacion, constancia.Tipo);
        Assert.Equal("ABCD1234EFGH", constancia.Codigo);
        Assert.Equal(expediente.Id, _repositorio.Adjuntos.Single(a => a.Id == adjunto.Id).ExpedienteId);
        Assert.Empty(_repositorio.Borradores);
        var beneficiario = Assert.Single(_repositorio.Beneficiarios);
        Assert.Equal("71234567", beneficiario.DniEnClaro);
        Assert.Equal(RelacionConElBeneficiario.Madre, beneficiario.Relacion);
    }

    [Fact]
    public async Task Un_tramite_con_costo_queda_pendiente_de_pago_sin_plazo()
    {
        var borrador = await CrearAsync(ParaMi(_conCosto.Id));
        await SubirAsync(borrador, "Solicitud firmada");

        var envio = await EnviarAsync(borrador);

        Assert.Equal(EstadoDeExpediente.PendientePago, envio.Valor.Expediente.Estado);
        Assert.True(envio.Valor.Expediente.DebePagar);
        Assert.Equal("15.00", envio.Valor.Expediente.Costo);
        Assert.Null(_repositorio.Presentaciones[0].Expediente.VenceEn);
        var beneficiario = Assert.Single(_repositorio.Beneficiarios);
        Assert.Equal(_solicitante.Dni, beneficiario.DniEnClaro); // para mí: el beneficiario es el propio solicitante
        Assert.Equal(2019, beneficiario.AnioEgreso);
    }

    [Fact]
    public async Task Al_enviar_se_audita_la_declaracion_y_se_avisa_por_correo_sin_datos_del_estudiante()
    {
        var borrador = await CrearAsync(EnRepresentacion(_gratuito.Id, RelacionConElBeneficiario.Padre));
        await SubirAsync(borrador, "Solicitud firmada");

        var envio = await EnviarAsync(borrador);

        var evento = Assert.Single(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.ExpedientePresentado);
        Assert.Equal(envio.Valor.Expediente.Id, evento.EntidadId);
        Assert.Equal(_solicitante.Id, evento.ActorUsuarioId);
        Assert.Equal(ServicioDePresentacion.VersionDeLaDeclaracion, evento.Motivo);
        var correo = Assert.Single(_bandeja.Mensajes);
        Assert.Equal(CanalDeMensaje.Correo, correo.Canal);
        Assert.Equal(PlantillasDeLaPresentacion.ExpedientePresentado, correo.Plantilla);
        Assert.Equal(_solicitante.Correo, correo.Destinatario);
        Assert.Equal("2026-000001", correo.Parametros["numero"]);
        Assert.DoesNotContain(correo.Parametros.Values, v => v.Contains("Luis", StringComparison.Ordinal) || v.Contains("71234567", StringComparison.Ordinal));
        Assert.Equal(1, _bandeja.Publicaciones);
    }

    [Fact]
    public async Task El_mismo_envio_repetido_devuelve_el_mismo_expediente_sin_tomar_otro_numero()
    {
        var borrador = await CrearAsync(ParaMi(_gratuito.Id));
        await SubirAsync(borrador, "Solicitud firmada");
        var clave = Guid.NewGuid();

        var primero = await EnviarAsync(borrador, clave);
        var segundo = await EnviarAsync(borrador, clave); // el borrador ya no existe: se responde por la clave

        Assert.True(segundo.EsExito, segundo.Error?.Codigo);
        Assert.True(segundo.Valor.YaExistia);
        Assert.Equal(primero.Valor.Expediente, segundo.Valor.Expediente);
        Assert.Equal(1, _repositorio.NumerosTomados);
        Assert.Single(_repositorio.Presentaciones);
    }

    [Fact]
    public async Task Si_otra_solicitud_con_la_misma_clave_gana_la_carrera_se_devuelve_la_suya()
    {
        var clave = Guid.NewGuid();
        var ganador = Expediente.Presentar(
            Institucion, NumeroDeExpediente.Crear(2026, 7), TramiteCongelado.Desde(_gratuito), _solicitante.Id, clave, Ahora,
            _calendario.Calendario.Horario, new HashSet<DateOnly>()).Valor.Expediente;
        var constancia = MesaPartes.Domain.Constancias.Constancia.Emitir(Institucion, ganador.Id, new MesaPartes.Domain.Constancias.ContenidoDeConstancia(
            TipoDeConstancia.Presentacion, NumeroDeExpediente.Crear(2026, 7), Ahora, Institucion, _gratuito.Nombre, null, "ZZZZ1234YYYY"), null);
        var borrador = await CrearAsync(ParaMi(_gratuito.Id));
        await SubirAsync(borrador, "Solicitud firmada");
        _repositorio.GanadorDeLaCarrera = (ganador, constancia); // se confirma justo antes que esta solicitud

        var envio = await EnviarAsync(borrador, clave);

        Assert.True(envio.EsExito, envio.Error?.Codigo);
        Assert.True(envio.Valor.YaExistia);
        Assert.Equal(ganador.Id, envio.Valor.Expediente.Id);
        Assert.Equal("2026-000007", envio.Valor.Expediente.Numero);
        Assert.Equal(constancia.Id, envio.Valor.Expediente.ConstanciaId);
        Assert.Single(_repositorio.Borradores); // esta solicitud se revirtió entera
    }

    [Fact]
    public async Task Sin_la_declaracion_de_veracidad_no_se_crea_el_expediente()
    {
        var borrador = await CrearAsync(ParaMi(_gratuito.Id));
        await SubirAsync(borrador, "Solicitud firmada");

        var envio = await EnviarAsync(borrador, declaracion: false);

        Assert.Equal("declaracion_requerida", envio.Error?.Codigo);
        Assert.Empty(_repositorio.Presentaciones);
        Assert.Single(_repositorio.Borradores);
    }

    [Fact]
    public async Task Falta_un_documento_obligatorio_y_el_apoderado_no_envia_sin_carta_poder()
    {
        var sinSolicitud = await CrearAsync(ParaMi(_gratuito.Id));
        var apoderado = await CrearAsync(EnRepresentacion(_gratuito.Id, RelacionConElBeneficiario.Apoderado));
        await SubirAsync(apoderado, "Solicitud firmada");

        var faltaSolicitud = await EnviarAsync(sinSolicitud);
        var faltaCarta = await EnviarAsync(apoderado);

        Assert.Equal("requisito_faltante", faltaSolicitud.Error?.Codigo);
        Assert.Equal("requisito_faltante", faltaCarta.Error?.Codigo);
        Assert.Empty(_repositorio.Presentaciones);
        Assert.Equal(0, _repositorio.NumerosTomados);
    }

    [Fact]
    public async Task Un_tramite_retirado_despues_de_elegirlo_no_se_presenta_y_se_audita_el_rechazo()
    {
        var borrador = await CrearAsync(ParaMi(_gratuito.Id));
        await SubirAsync(borrador, "Solicitud firmada");
        _gratuito.Desactivar();

        var envio = await EnviarAsync(borrador);

        Assert.Equal("tramite_no_disponible", envio.Error?.Codigo);
        Assert.Empty(_repositorio.Presentaciones);
        Assert.Contains(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.ExpedientePresentacionRechazada && e.Motivo == "tramite_no_disponible");
    }

    [Fact]
    public async Task Con_la_institucion_desactivada_o_sin_horario_al_enviar_no_se_presenta()
    {
        var borrador = await CrearAsync(ParaMi(_gratuito.Id));
        await SubirAsync(borrador, "Solicitud firmada");

        _repositorio.InstitucionActiva = false;
        var desactivada = await EnviarAsync(borrador);
        _repositorio.InstitucionActiva = true;
        _calendario.Calendario = CalendarioDeLaInstitucion.SinConfigurar;
        var sinHorario = await EnviarAsync(borrador);

        Assert.Equal("institucion_no_disponible", desactivada.Error?.Codigo);
        Assert.Equal("horario_requerido", sinHorario.Error?.Codigo);
        Assert.Empty(_repositorio.Presentaciones);
        Assert.Equal(0, _repositorio.NumerosTomados);
    }
}
