using System.Text;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Gestion;
using MesaPartes.Application.Tests.Presentacion;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Firmas;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Gestion;

/// <summary>
/// T296 (FR-234, FR-240, FR-246, FR-247, FR-252, FR-302, FR-305; enmiendas 16 y 23): el director aprueba o deniega y firma el
/// documento de respuesta vigente, cuya huella se recalcula sobre lo guardado en el almacén. La firma y su auditoría se guardan
/// con el movimiento en un solo guardado; si algo no corresponde, no queda nada. El expediente firmado muestra la firma y su
/// verificación, y una posible alteración queda en la auditoría. Devolver un resuelto para corregir conserva la firma anterior.
/// </summary>
public sealed class ResolverTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid AreaMesa = Guid.NewGuid();
    private static readonly Guid AreaSecretaria = Guid.NewGuid();
    private static readonly Guid AreaDireccion = Guid.NewGuid();
    private static readonly DateTimeOffset Presentado = new(2026, 9, 1, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ahora = new(2026, 9, 2, 15, 0, 0, TimeSpan.Zero); // miércoles 10:00 en Lima

    private static readonly byte[] Certificado = Encoding.ASCII.GetBytes("%PDF-1.7\ncertificado de estudios\n%%EOF");
    private static readonly byte[] CertificadoCorregido = Encoding.ASCII.GetBytes("%PDF-1.7\ncertificado de estudios corregido\n%%EOF");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly RepositorioDeGestionFalso _repositorio = new();
    private readonly AlmacenDeDocumentosFalso _almacen = new();
    private readonly AuditoriaDePresentacionFalsa _auditoria = new();
    private readonly ServicioDeGestion _gestion;
    private readonly ActorDeGestion _mesa = new(Guid.NewGuid(), Roles.MesaDePartes, AreaMesa, "idx-mesa");
    private readonly ActorDeGestion _responsable = new(Guid.NewGuid(), Roles.ResponsableDeArea, AreaSecretaria, "idx-responsable");
    private readonly ActorDeGestion _director = new(Guid.NewGuid(), Roles.Director, AreaDireccion, "idx-director");
    private readonly Expediente _expediente;

    public ResolverTests()
    {
        _gestion = new ServicioDeGestion(
            _repositorio, _almacen, new CalendarioFalso(), new BandejaFalsa(), _auditoria, new ContextoDePresentacionFalso(Institucion),
            new RelojDePresentacion(Ahora), new GeneradorDeCodigosFalso());
        _repositorio.Agregar(_mesa);
        _repositorio.Agregar(_responsable);
        _repositorio.Agregar(_director);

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
        _repositorio.Agregar(new ExpedienteParaGestion(
            _expediente, "idx-solicitante", "idx-beneficiario", RelacionConElBeneficiario.Propio, "maria@ejemplo.pe", Guid.NewGuid(), "987654321"));
    }

    /// <summary>Deriva a Secretaría, la responsable toma, adjunta la respuesta y la envía a aprobación.</summary>
    private async Task ParaAprobacionAsync(byte[]? respuesta = null)
    {
        var solicitud = _expediente.TramiteCongelado.Requisitos[0].Id.ToString();
        Assert.True((await _gestion.VerificarYDerivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id,
            new EntradaVerificarYDerivar(_expediente.Version, [new FilaDeVerificacion(solicitud, true)], null, null, null, null), Ct)).EsExito);
        Assert.True((await _gestion.TomarAsync(_responsable.Id, _responsable.Rol, _expediente.Id, _expediente.Version, Ct)).EsExito);
        await AdjuntarYEnviarAsync(respuesta ?? Certificado);
    }

    private async Task AdjuntarYEnviarAsync(byte[] respuesta)
    {
        var adjunto = await _gestion.AdjuntarRespuestaAsync(
            _responsable.Id, _responsable.Rol, _expediente.Id, "Certificado_2026-000123.pdf", respuesta, _expediente.Version, Ct);
        Assert.True(adjunto.EsExito, adjunto.Error?.Codigo);
        Assert.True((await _gestion.EnviarAAprobacionAsync(_responsable.Id, _responsable.Rol, _expediente.Id, _expediente.Version, Ct)).EsExito);
    }

    private Task<Resultado<ExpedienteDeGestionVista>> ResolverAsync(
        string? resultado, string? motivo = null, ActorDeGestion? actor = null, int? version = null)
    {
        var quien = actor ?? _director;
        return _gestion.ResolverAsync(quien.Id, quien.Rol, _expediente.Id,
            new EntradaResolver(version ?? _expediente.Version, resultado, motivo), Ct);
    }

    private Adjunto Respuesta() => _repositorio.Adjuntos.Last(a => a.Rol == RolDeAdjunto.Respuesta);

    private List<string> Acciones() => [.. _auditoria.Eventos.Select(e => e.Accion)];

    /// <summary>Nada de la decisión quedó guardado: ni firma, ni movimiento <c>resuelto</c>, ni cambio de estado o versión.</summary>
    private void SinResolver(int version)
    {
        Assert.Empty(_repositorio.Firmas);
        Assert.DoesNotContain(_repositorio.Movimientos, m => m.Accion == AccionDeMovimiento.Resuelto);
        Assert.Equal(EstadoDeExpediente.ParaAprobacion, _expediente.Estado);
        Assert.Equal(version, _expediente.Version);
        Assert.DoesNotContain(CatalogoDeAcciones.ExpedienteResuelto, Acciones());
        Assert.DoesNotContain(CatalogoDeAcciones.FirmaRegistrada, Acciones());
    }

    [Fact]
    public async Task El_director_aprueba_y_firma_el_documento_vigente_con_su_auditoria_en_un_solo_guardado()
    {
        await ParaAprobacionAsync();
        var guardadosAntes = _repositorio.Guardados;

        var resuelto = await ResolverAsync(ResultadoDeFirma.Aprobado);

        Assert.True(resuelto.EsExito, resuelto.Error?.Codigo);
        Assert.Equal(guardadosAntes + 1, _repositorio.Guardados);
        Assert.Equal(EstadoDeExpediente.Resuelto, _expediente.Estado);
        Assert.Equal(AreaMesa, _expediente.AreaActualId); // T491: tras firmar vuelve a mesa de partes
        Assert.Null(_expediente.PersonaAsignadaId);

        var firma = Assert.Single(_repositorio.Firmas);
        Assert.Equal(Respuesta().Id, firma.AdjuntoId);
        Assert.Equal(_director.Id, firma.FirmanteId);
        Assert.Equal(ResultadoDeFirma.Aprobado, firma.Resultado);
        Assert.Equal(ReglasDeDocumentos.Huella(Certificado), firma.Sha256);
        Assert.Equal(Ahora, firma.FirmadoEn);
        Assert.Single(_repositorio.Movimientos, m => m.Accion == AccionDeMovimiento.Resuelto);

        var resolucion = Assert.Single(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.ExpedienteResuelto);
        Assert.Equal(ResultadoDeAuditoria.Exito, resolucion.Resultado);
        Assert.Equal(_expediente.Id, resolucion.EntidadId);
        var registro = Assert.Single(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.FirmaRegistrada);
        Assert.Equal("firma", registro.EntidadTipo);
        Assert.Equal(firma.Id, registro.EntidadId);
        Assert.Equal(_director.Id, registro.ActorUsuarioId);
    }

    [Fact]
    public async Task Al_firmar_se_congelan_nombre_cargo_y_area_y_cambiar_la_cuenta_despues_no_altera_la_etiqueta()
    {
        await ParaAprobacionAsync();
        _repositorio.Identidades[_director.Id] = new IdentidadDelPersonal("Jorge Palomino Ccori", "Director", "Dirección");

        var vista = (await ResolverAsync(ResultadoDeFirma.Aprobado)).Valor;

        var firma = Assert.Single(_repositorio.Firmas);
        Assert.Equal("Jorge Palomino Ccori", firma.FirmanteNombre);
        Assert.Equal("Director", firma.FirmanteCargo);
        Assert.Equal("Dirección", firma.AreaNombre);
        Assert.Equal("ABCD1234EFGH", firma.CodigoDeVerificacion);
        var etiqueta = vista.Firma!.Etiqueta!; // la respuesta de firmar
        Assert.Equal("Firmado electrónicamente por Jorge Palomino Ccori, Director, Dirección", etiqueta.Texto);
        Assert.Equal("02/09/2026 10:00 a. m.", etiqueta.FechaYHora);
        Assert.Equal(ReglasDeDocumentos.Huella(Certificado), etiqueta.Sha256);
        Assert.Equal("ABCD1234EFGH", etiqueta.CodigoDeVerificacion);
        Assert.Equal("Firma electrónica simple. No es firma digital con certificado acreditado", etiqueta.Leyenda);

        _repositorio.Identidades[_director.Id] = new IdentidadDelPersonal("Otro Nombre", "Subdirector", "Otra área");
        var despues = (await _gestion.ObtenerAsync(_director.Id, _director.Rol, _expediente.Id, Ct)).Valor;
        Assert.Equal(etiqueta, despues.Firma!.Etiqueta); // la pantalla del director tras firmar
    }

    [Fact]
    public async Task La_vista_del_expediente_resuelto_trae_la_firma_verificada_y_ya_no_se_puede_devolver()
    {
        await ParaAprobacionAsync();

        var vista = (await ResolverAsync(ResultadoDeFirma.Aprobado)).Valor;

        Assert.Equal(EstadoDeExpediente.Resuelto, vista.Estado);
        var firma = Assert.IsType<FirmaDeGestionVista>(vista.Firma);
        Assert.Equal("Jorge Palomino Ccori · Director", firma.Firmante);
        Assert.Equal(Ahora, firma.FirmadoEn);
        Assert.Equal(ResultadoDeFirma.Aprobado, firma.Resultado);
        Assert.Equal(ReglasDeDocumentos.Huella(Certificado), firma.Sha256);
        Assert.True(firma.DocumentoIntegro);
        Assert.Equal(firma.Sha256, firma.Sha256Actual);
        Assert.Empty(vista.AccionesPermitidas); // T490 (FR-318): firmada la respuesta, el director ya no devuelve
        Assert.DoesNotContain(CatalogoDeAcciones.FirmaAlteracionDetectada, Acciones());
    }

    [Fact]
    public async Task Denegar_guarda_el_motivo_recortado_en_la_firma()
    {
        await ParaAprobacionAsync();

        var resuelto = await ResolverAsync(ResultadoDeFirma.Denegado, "  Las notas de 5.º de primaria no están regularizadas.  ");

        Assert.True(resuelto.EsExito, resuelto.Error?.Codigo);
        var firma = Assert.Single(_repositorio.Firmas);
        Assert.Equal(ResultadoDeFirma.Denegado, firma.Resultado);
        Assert.Equal("Las notas de 5.º de primaria no están regularizadas.", firma.Motivo);
        Assert.Equal(ResultadoDeFirma.Denegado, resuelto.Valor.Firma!.Resultado);
    }

    [Theory]
    [InlineData(ResultadoDeFirma.Denegado, null)]
    [InlineData(ResultadoDeFirma.Denegado, "   ")]
    [InlineData(ResultadoDeFirma.Aprobado, "Conforme.")]
    [InlineData("observado", null)]
    [InlineData(null, null)]
    public async Task Una_decision_invalida_responde_validacion_y_no_guarda_nada(string? resultado, string? motivo)
    {
        await ParaAprobacionAsync();
        var version = _expediente.Version;

        var resuelto = await ResolverAsync(resultado, motivo);

        Assert.Equal("validacion", resuelto.Error!.Codigo);
        SinResolver(version);
    }

    [Fact]
    public async Task Un_motivo_de_denegacion_de_mas_de_500_caracteres_responde_validacion_y_no_guarda_nada()
    {
        await ParaAprobacionAsync();
        var version = _expediente.Version;

        var resuelto = await ResolverAsync(ResultadoDeFirma.Denegado, new string('m', 501));

        Assert.Equal("validacion", resuelto.Error!.Codigo);
        SinResolver(version);
    }

    [Fact]
    public async Task Sin_documento_de_respuesta_responde_documento_de_respuesta_requerido_y_no_guarda_nada()
    {
        await ParaAprobacionAsync();
        _repositorio.Adjuntos.RemoveAll(a => a.Rol == RolDeAdjunto.Respuesta);
        var version = _expediente.Version;

        var resuelto = await ResolverAsync(ResultadoDeFirma.Aprobado);

        Assert.Equal("documento_de_respuesta_requerido", resuelto.Error!.Codigo);
        SinResolver(version);
    }

    [Fact]
    public async Task Se_firma_el_ultimo_documento_de_respuesta_adjuntado()
    {
        await ParaAprobacionAsync();
        var primero = Respuesta();
        Assert.True((await _gestion.DevolverAsync(_director.Id, _director.Rol, _expediente.Id,
            new EntradaConMotivo(_expediente.Version, "Falta el sello."), Ct)).EsExito);
        await AdjuntarYEnviarAsync(CertificadoCorregido);

        await ResolverAsync(ResultadoDeFirma.Aprobado);

        var firma = Assert.Single(_repositorio.Firmas);
        Assert.NotEqual(primero.Id, firma.AdjuntoId);
        Assert.Equal(Respuesta().Id, firma.AdjuntoId);
        Assert.Equal(ReglasDeDocumentos.Huella(CertificadoCorregido), firma.Sha256);
    }

    [Fact]
    public async Task La_huella_se_recalcula_sobre_el_contenido_guardado_en_el_almacen_al_firmar()
    {
        await ParaAprobacionAsync();
        _almacen.Objetos[Respuesta().ClaveObjeto] = CertificadoCorregido;

        await ResolverAsync(ResultadoDeFirma.Aprobado);

        Assert.Equal(ReglasDeDocumentos.Huella(CertificadoCorregido), Assert.Single(_repositorio.Firmas).Sha256);
    }

    [Fact]
    public async Task Quien_no_es_director_recibe_sin_permiso_y_no_se_firma_nada()
    {
        await ParaAprobacionAsync();
        var version = _expediente.Version;

        var delResponsable = await ResolverAsync(ResultadoDeFirma.Aprobado, actor: _responsable);
        var deMesa = await ResolverAsync(ResultadoDeFirma.Aprobado, actor: _mesa);

        Assert.Equal("sin_permiso", delResponsable.Error!.Codigo);
        Assert.Equal("sin_permiso", deMesa.Error!.Codigo);
        SinResolver(version);
    }

    [Fact]
    public async Task El_director_que_es_solicitante_o_beneficiario_no_resuelve_su_propio_expediente()
    {
        await ParaAprobacionAsync();
        var version = _expediente.Version;
        var directorBeneficiario = new ActorDeGestion(Guid.NewGuid(), Roles.Director, AreaDireccion, "idx-beneficiario");
        _repositorio.Agregar(directorBeneficiario);

        var resuelto = await ResolverAsync(ResultadoDeFirma.Aprobado, actor: directorBeneficiario);

        Assert.Equal("expediente_propio", resuelto.Error!.Codigo);
        Assert.Contains(CatalogoDeAcciones.ExpedienteAccesoDenegadoPropio, Acciones());
        SinResolver(version);
    }

    [Fact]
    public async Task Con_una_version_vieja_responde_conflicto_de_estado_y_no_firma()
    {
        await ParaAprobacionAsync();
        var version = _expediente.Version;

        var resuelto = await ResolverAsync(ResultadoDeFirma.Aprobado, version: version - 1);

        Assert.Equal("conflicto_de_estado", resuelto.Error!.Codigo);
        Assert.Contains(CatalogoDeAcciones.ExpedienteConflictoDeEstado, Acciones());
        SinResolver(version);
    }

    [Fact]
    public async Task Si_otra_solicitud_guarda_primero_no_queda_la_firma_y_responde_conflicto_de_estado()
    {
        await ParaAprobacionAsync();
        _repositorio.OtraSolicitudGanaLaCarrera = true;

        var resuelto = await ResolverAsync(ResultadoDeFirma.Aprobado);

        Assert.Equal("conflicto_de_estado", resuelto.Error!.Codigo);
        Assert.Empty(_repositorio.Firmas);
        Assert.DoesNotContain(_repositorio.Movimientos, m => m.Accion == AccionDeMovimiento.Resuelto);
    }

    [Fact]
    public async Task Un_expediente_que_no_esta_para_aprobacion_no_se_firma_y_queda_auditado()
    {
        var solicitud = _expediente.TramiteCongelado.Requisitos[0].Id.ToString();
        await _gestion.VerificarYDerivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id,
            new EntradaVerificarYDerivar(_expediente.Version, [new FilaDeVerificacion(solicitud, true)], null, null, null, null), Ct);

        var resuelto = await ResolverAsync(ResultadoDeFirma.Aprobado);

        Assert.Equal("transicion_no_permitida", resuelto.Error!.Codigo);
        Assert.Contains(CatalogoDeAcciones.ExpedienteTransicionRechazada, Acciones());
        Assert.Empty(_repositorio.Firmas);
    }

    [Fact]
    public async Task Al_abrir_un_expediente_firmado_cuyo_documento_cambio_informa_la_posible_alteracion_y_la_audita()
    {
        await ParaAprobacionAsync();
        await ResolverAsync(ResultadoDeFirma.Aprobado);
        byte[] alterado = [.. Certificado];
        alterado[^2] ^= 0x01;
        _almacen.Objetos[Respuesta().ClaveObjeto] = alterado;

        var vista = await _gestion.ObtenerAsync(_responsable.Id, _responsable.Rol, _expediente.Id, Ct);

        Assert.True(vista.EsExito);
        var firma = vista.Valor.Firma!;
        Assert.False(firma.DocumentoIntegro);
        Assert.Equal(ReglasDeDocumentos.Huella(Certificado), firma.Sha256);
        Assert.Equal(ReglasDeDocumentos.Huella(alterado), firma.Sha256Actual);
        var alerta = Assert.Single(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.FirmaAlteracionDetectada);
        Assert.Equal("firma", alerta.EntidadTipo);
        Assert.Equal(Assert.Single(_repositorio.Firmas).Id, alerta.EntidadId);
        Assert.Equal(_responsable.Id, alerta.ActorUsuarioId);
    }

    [Fact]
    public async Task Si_el_documento_firmado_ya_no_esta_en_el_almacen_tampoco_esta_integro()
    {
        await ParaAprobacionAsync();
        await ResolverAsync(ResultadoDeFirma.Aprobado);
        _almacen.Objetos.Remove(Respuesta().ClaveObjeto);

        var firma = (await _gestion.ObtenerAsync(_director.Id, _director.Rol, _expediente.Id, Ct)).Valor.Firma!;

        Assert.False(firma.DocumentoIntegro);
        Assert.Null(firma.Sha256Actual);
        Assert.Contains(CatalogoDeAcciones.FirmaAlteracionDetectada, Acciones());
    }

    [Fact]
    public async Task Un_expediente_sin_firmar_no_trae_firma()
    {
        await ParaAprobacionAsync();

        var vista = await _gestion.ObtenerAsync(_director.Id, _director.Rol, _expediente.Id, Ct);

        Assert.Null(vista.Valor.Firma);
    }

    [Fact]
    public async Task Devolver_un_resuelto_responde_respuesta_ya_firmada_y_no_cambia_el_expediente_ni_la_firma()
    {
        await ParaAprobacionAsync();
        await ResolverAsync(ResultadoDeFirma.Aprobado);
        var anterior = Assert.Single(_repositorio.Firmas);
        var version = _expediente.Version;
        var movimientos = _repositorio.Movimientos.Count;

        foreach (var actor in new[] { _responsable, _director })
        {
            var devuelto = await _gestion.DevolverAsync(actor.Id, actor.Rol, _expediente.Id,
                new EntradaConMotivo(_expediente.Version, "El certificado tiene un error en el grado."), Ct);

            Assert.Equal("respuesta_ya_firmada", devuelto.Error!.Codigo);
            Assert.Equal(TipoDeError.Conflicto, devuelto.Error.Tipo);
        }

        Assert.Equal(EstadoDeExpediente.Resuelto, _expediente.Estado);
        Assert.Equal(version, _expediente.Version);
        Assert.Equal(movimientos, _repositorio.Movimientos.Count);
        Assert.Same(anterior, Assert.Single(_repositorio.Firmas));
    }

    [Fact]
    public async Task Antes_de_firmar_el_director_si_devuelve_con_motivo_y_sin_motivo_se_rechaza()
    {
        await ParaAprobacionAsync();

        var sinMotivo = await _gestion.DevolverAsync(_director.Id, _director.Rol, _expediente.Id, new EntradaConMotivo(_expediente.Version, " "), Ct);
        var conMotivo = await _gestion.DevolverAsync(_director.Id, _director.Rol, _expediente.Id,
            new EntradaConMotivo(_expediente.Version, "Falta el sello."), Ct);

        Assert.Equal("validacion", sinMotivo.Error!.Codigo);
        Assert.True(conMotivo.EsExito, conMotivo.Error?.Codigo);
        Assert.Equal(EstadoDeExpediente.EnAtencion, _expediente.Estado);
    }
}
