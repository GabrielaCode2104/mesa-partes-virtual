using System.Text;
using MesaPartes.Application.Gestion;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Tests.Presentacion;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Gestion;

/// <summary>
/// T485 (enmienda 32, FR-308, FR-310, R-234): el personal abre los documentos del legajo con una ruta de gestión. Puede abrirlos
/// quien tiene el expediente en su poder, quien ya pasó por él y las áreas de los pasos pendientes de la ruta; mesa de partes, en
/// toda la institución. Sin acceso responde <c>sin_permiso</c> y, si el documento no existe en la institución, <c>no_encontrado</c>.
/// </summary>
public sealed class DocumentosDelLegajoTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid AreaMesa = Guid.NewGuid();
    private static readonly Guid AreaSecretaria = Guid.NewGuid();
    private static readonly Guid AreaDireccion = Guid.NewGuid();
    private static readonly Guid AreaTesoreria = Guid.NewGuid();
    private static readonly DateTimeOffset Presentado = new(2026, 9, 1, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ahora = new(2026, 9, 2, 15, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\nsolicitud del administrado\n%%EOF");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly RepositorioDeGestionFalso _repositorio = new();
    private readonly AlmacenDeDocumentosFalso _almacen = new();
    private readonly AuditoriaDePresentacionFalsa _auditoria = new();
    private readonly ServicioDeGestion _gestion;
    private readonly Guid _solicitante = Guid.NewGuid();
    private readonly ActorDeGestion _mesa = new(Guid.NewGuid(), Roles.MesaDePartes, AreaMesa, "idx-mesa");
    private readonly ActorDeGestion _secretaria = new(Guid.NewGuid(), Roles.ResponsableDeArea, AreaSecretaria, "idx-secretaria");
    private readonly ActorDeGestion _direccion = new(Guid.NewGuid(), Roles.Director, AreaDireccion, "idx-direccion");
    private readonly ActorDeGestion _tesoreria = new(Guid.NewGuid(), Roles.ResponsableDeArea, AreaTesoreria, "idx-tesoreria");
    private readonly Expediente _expediente;
    private readonly Adjunto _solicitud;

    public DocumentosDelLegajoTests()
    {
        _gestion = new ServicioDeGestion(_repositorio, _almacen, new CalendarioFalso(), new BandejaFalsa(), _auditoria,
            new ContextoDePresentacionFalso(Institucion), new RelojDePresentacion(Ahora), new GeneradorDeCodigosFalso(), OpcionesDeMensajeria.Encendido);
        foreach (var actor in new[] { _mesa, _secretaria, _direccion, _tesoreria })
        {
            _repositorio.Agregar(actor);
        }

        var tramite = Tramite.Crear(Institucion, "Constancia de estudios", "Constancia.", Dinero.Crear(0m).Valor, 10, AreaMesa,
            [new NuevoRequisito("Solicitud dirigida al director", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre)],
            [
                new NuevoPaso(AreaMesa, AccionDePaso.RevisarRequisitos),
                new NuevoPaso(AreaSecretaria, AccionDePaso.RevisarVistoBueno),
                new NuevoPaso(AreaDireccion, AccionDePaso.AprobarFirmar),
            ]).Valor;
        var horario = HorarioDeAtencion.Crear([.. Enumerable.Range(1, 5).Select(d => new TramoDeAtencion(d, new TimeOnly(8, 0), new TimeOnly(17, 0)))]).Valor;
        _expediente = Expediente.Presentar(Institucion, NumeroDeExpediente.Crear(2026, 7), TramiteCongelado.Desde(tramite), _solicitante,
            Guid.NewGuid(), Presentado, horario, new HashSet<DateOnly>()).Valor.Expediente;
        _repositorio.Agregar(new ExpedienteParaGestion(_expediente, "idx-solicitante", "idx-beneficiario", RelacionConElBeneficiario.Propio, "rosa@ejemplo.pe"));
        _solicitud = Adjunto.DeSubsanacion(Institucion, _expediente.Id, null, "Solicitud.pdf", ReglasDeDocumentos.Validar(Pdf).Valor, Presentado);
        _solicitud.Rol = RolDeAdjunto.Requisito; // un requisito de la presentación, que el personal ve siempre
        _repositorio.Adjuntos.Add(_solicitud);
        _almacen.Objetos[_solicitud.ClaveObjeto] = Pdf;
    }

    private async Task DerivarASecretariaAsync()
    {
        var verificacion = new EntradaVerificarYDerivar(
            1, [new FilaDeVerificacion(_expediente.TramiteCongelado.Requisitos[0].Id.ToString(), true)], null, null, null, null);
        Assert.True((await _gestion.VerificarYDerivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, verificacion, Ct)).EsExito);
    }

    private Task<Resultado<Application.Expedientes.DocumentoDescargado>> AbrirAsync(ActorDeGestion actor, Guid? documento = null)
        => _gestion.AbrirDocumentoDelLegajoAsync(actor.Id, actor.Rol, _expediente.Id, documento ?? _solicitud.Id, "10.0.0.1", Ct);

    private Adjunto Interno(string nombre, DateTimeOffset cuando)
    {
        var interno = new Adjunto
        {
            Id = Guid.CreateVersion7(), InstitucionId = Institucion, ExpedienteId = _expediente.Id, Rol = RolDeAdjunto.Interno,
            NombreOriginalEnClaro = nombre, TipoContenido = "pdf", TamanoBytes = Pdf.Length, Sha256 = _solicitud.Sha256,
            ClaveObjeto = $"interno/{Guid.NewGuid():D}", SubidoEn = cuando,
        };
        _repositorio.Adjuntos.Add(interno);
        return interno;
    }

    private Adjunto Resultado(string nombre, DateTimeOffset cuando)
    {
        var resultado = Adjunto.DeRespuesta(Institucion, _expediente.Id, nombre, ReglasDeDocumentos.Validar(Pdf).Valor, cuando);
        _repositorio.Adjuntos.Add(resultado);
        return resultado;
    }

    [Fact]
    public async Task El_legajo_agrupa_documentos_del_administrado_internos_y_el_resultado_vigente()
    {
        await DerivarASecretariaAsync();
        var interno = Interno("Informe de Secretaría.pdf", Ahora.AddHours(-3));
        Resultado("Borrador.pdf", Ahora.AddHours(-2));
        var vigente = Resultado("Constancia.pdf", Ahora.AddHours(-1));

        var vista = await _gestion.ObtenerAsync(_secretaria.Id, _secretaria.Rol, _expediente.Id, Ct);

        var legajo = vista.Valor.Legajo!;
        Assert.Equal([_solicitud.Id], legajo.DocumentosDelAdministrado.Select(a => a.Id));
        Assert.Equal([interno.Id], legajo.DocumentosInternos.Select(a => a.Id));
        Assert.Equal(vigente.Id, legajo.DocumentoResultado!.Id);
    }

    [Fact]
    public async Task El_director_con_un_paso_pendiente_ve_el_legajo_completo_y_no_solo_la_respuesta()
    {
        await DerivarASecretariaAsync();
        Interno("Informe de Secretaría.pdf", Ahora.AddHours(-3));
        Resultado("Constancia.pdf", Ahora.AddHours(-1));

        var legajo = (await _gestion.ObtenerAsync(_direccion.Id, _direccion.Rol, _expediente.Id, Ct)).Valor.Legajo!;

        Assert.Single(legajo.DocumentosDelAdministrado);
        Assert.Single(legajo.DocumentosInternos);
        Assert.NotNull(legajo.DocumentoResultado);
    }

    [Fact]
    public async Task Quien_no_ve_el_legajo_recibe_el_expediente_sin_legajo()
    {
        await DerivarASecretariaAsync();

        var vista = await _gestion.ObtenerAsync(_tesoreria.Id, _tesoreria.Rol, _expediente.Id, Ct);

        Assert.True(vista.EsExito);
        Assert.Null(vista.Valor.Legajo);
    }

    [Fact]
    public async Task Mesa_de_partes_ve_el_legajo_de_toda_la_institucion()
    {
        await DerivarASecretariaAsync();

        Assert.NotNull((await _gestion.ObtenerAsync(_mesa.Id, _mesa.Rol, _expediente.Id, Ct)).Valor.Legajo);
    }

    [Fact]
    public async Task Quien_tiene_el_expediente_en_su_poder_abre_un_documento_del_administrado()
    {
        await DerivarASecretariaAsync();

        var abierto = await AbrirAsync(_secretaria);

        Assert.True(abierto.EsExito, abierto.Error?.Codigo);
        Assert.Equal(Pdf, abierto.Valor.Contenido);
        Assert.Equal("application/pdf", abierto.Valor.TipoDeContenido);
        Assert.Contains(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.AdjuntoDescargado && e.ActorUsuarioId == _secretaria.Id);
    }

    [Fact]
    public async Task Mesa_de_partes_abre_documentos_de_toda_la_institucion()
    {
        await DerivarASecretariaAsync();

        Assert.True((await AbrirAsync(_mesa)).EsExito);
    }

    [Fact]
    public async Task El_area_de_un_paso_pendiente_de_la_ruta_ya_abre_el_legajo()
    {
        await DerivarASecretariaAsync();

        var abierto = await AbrirAsync(_direccion);

        Assert.True(abierto.EsExito, abierto.Error?.Codigo);
    }

    [Fact]
    public async Task El_area_que_ya_paso_por_el_expediente_lo_sigue_viendo()
    {
        await DerivarASecretariaAsync();
        _repositorio.Movimientos.Add(new Movimiento
        {
            Id = Guid.NewGuid(), InstitucionId = Institucion, ExpedienteId = _expediente.Id, Secuencia = 90, Accion = AccionDeMovimiento.Derivado,
            OcurridoEn = Ahora, AreaOrigenId = AreaTesoreria, AreaDestinoId = AreaSecretaria,
        });

        Assert.True((await AbrirAsync(_tesoreria)).EsExito);
    }

    [Fact]
    public async Task Un_area_que_no_tiene_el_expediente_ni_paso_por_el_ni_esta_en_su_ruta_recibe_sin_permiso()
    {
        await DerivarASecretariaAsync();

        var abierto = await AbrirAsync(_tesoreria);

        Assert.Equal("sin_permiso", abierto.Error!.Codigo);
    }

    [Fact]
    public async Task Quien_no_es_personal_de_gestion_recibe_sin_permiso()
    {
        var abierto = await _gestion.AbrirDocumentoDelLegajoAsync(
            Guid.NewGuid(), Roles.AdministradorDeInstitucion, _expediente.Id, _solicitud.Id, null, Ct);

        Assert.Equal("sin_permiso", abierto.Error!.Codigo);
    }

    [Fact]
    public async Task Un_documento_que_no_es_del_expediente_responde_no_encontrado()
    {
        await DerivarASecretariaAsync();

        var abierto = await AbrirAsync(_secretaria, Guid.NewGuid());

        Assert.Equal("no_encontrado", abierto.Error!.Codigo);
    }

    [Fact]
    public async Task Un_documento_que_el_almacen_no_tiene_responde_no_encontrado()
    {
        await DerivarASecretariaAsync();
        _almacen.Objetos.Clear();

        var abierto = await AbrirAsync(_secretaria);

        Assert.Equal("no_encontrado", abierto.Error!.Codigo);
    }

    [Fact]
    public async Task Un_expediente_que_no_existe_responde_no_encontrado()
    {
        var abierto = await _gestion.AbrirDocumentoDelLegajoAsync(_mesa.Id, _mesa.Rol, Guid.NewGuid(), _solicitud.Id, null, Ct);

        Assert.Equal("no_encontrado", abierto.Error!.Codigo);
    }

    [Fact]
    public async Task El_personal_no_abre_los_documentos_de_su_propio_expediente()
    {
        _repositorio.Agregar(new ExpedienteParaGestion(_expediente, _secretaria.DniIdx, "idx-beneficiario", RelacionConElBeneficiario.Propio, "rosa@ejemplo.pe"));
        await DerivarASecretariaAsync();

        var abierto = await AbrirAsync(_secretaria);

        Assert.Equal("expediente_propio", abierto.Error!.Codigo);
    }
}
