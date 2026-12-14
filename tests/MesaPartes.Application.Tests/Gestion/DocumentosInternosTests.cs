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
/// T488 (enmienda 32, FR-309, FR-311): cualquier oficina que tiene el expediente adjunta documentos complementarios internos. Se
/// guardan cifrados con su área, su autor y la hora, cuentan con un cupo propio de 10 archivos y 20 MB, no se entregan al
/// administrado y quedan en la auditoría.
/// </summary>
public sealed class DocumentosInternosTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid AreaMesa = Guid.NewGuid();
    private static readonly Guid AreaSecretaria = Guid.NewGuid();
    private static readonly Guid AreaDireccion = Guid.NewGuid();
    private static readonly Guid AreaTesoreria = Guid.NewGuid();
    private static readonly DateTimeOffset Presentado = new(2026, 9, 1, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ahora = new(2026, 9, 2, 15, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\ninforme interno\n%%EOF");
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly RepositorioDeGestionFalso _repositorio = new();
    private readonly AlmacenDeDocumentosFalso _almacen = new();
    private readonly AuditoriaDePresentacionFalsa _auditoria = new();
    private readonly ServicioDeGestion _gestion;
    private readonly ActorDeGestion _mesa = new(Guid.NewGuid(), Roles.MesaDePartes, AreaMesa, "idx-mesa");
    private readonly ActorDeGestion _secretaria = new(Guid.NewGuid(), Roles.ResponsableDeArea, AreaSecretaria, "idx-secretaria");
    private readonly ActorDeGestion _tesoreria = new(Guid.NewGuid(), Roles.ResponsableDeArea, AreaTesoreria, "idx-tesoreria");
    private readonly Expediente _expediente;

    public DocumentosInternosTests()
    {
        _gestion = new ServicioDeGestion(_repositorio, _almacen, new CalendarioFalso(), new BandejaFalsa(), _auditoria,
            new ContextoDePresentacionFalso(Institucion), new RelojDePresentacion(Ahora), new GeneradorDeCodigosFalso(), OpcionesDeMensajeria.Encendido);
        foreach (var actor in new[] { _mesa, _secretaria, _tesoreria })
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
        _expediente = Expediente.Presentar(Institucion, NumeroDeExpediente.Crear(2026, 7), TramiteCongelado.Desde(tramite), Guid.NewGuid(),
            Guid.NewGuid(), Presentado, horario, new HashSet<DateOnly>()).Valor.Expediente;
        _repositorio.Agregar(new ExpedienteParaGestion(_expediente, "idx-solicitante", "idx-beneficiario", RelacionConElBeneficiario.Propio, "rosa@ejemplo.pe"));
    }

    private async Task DerivarASecretariaAsync()
    {
        var verificacion = new EntradaVerificarYDerivar(
            1, [new FilaDeVerificacion(_expediente.TramiteCongelado.Requisitos[0].Id.ToString(), true)], null, null, null, null);
        Assert.True((await _gestion.VerificarYDerivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, verificacion, Ct)).EsExito);
    }

    private Task<Resultado<Application.Presentacion.AdjuntoVista>> AdjuntarAsync(
        ActorDeGestion actor, byte[]? contenido = null, string nombre = "Informe.pdf", int? version = null)
        => _gestion.AdjuntarDocumentoInternoAsync(actor.Id, actor.Rol, _expediente.Id, nombre, contenido ?? Pdf, version, Ct);

    [Fact]
    public async Task La_oficina_que_tiene_el_expediente_adjunta_un_documento_interno_cifrado_con_su_area_y_autor()
    {
        await DerivarASecretariaAsync();

        var adjunto = await AdjuntarAsync(_secretaria);

        Assert.True(adjunto.EsExito, adjunto.Error?.Codigo);
        Assert.Equal(RolDeAdjunto.Interno, adjunto.Valor.Rol);
        var guardado = Assert.Single(_repositorio.Adjuntos, a => a.Rol == RolDeAdjunto.Interno);
        Assert.Equal(AreaSecretaria, guardado.AreaId);
        Assert.Equal(_secretaria.Id, guardado.SubidoPorId);
        Assert.Equal(Ahora, guardado.SubidoEn);
        Assert.Equal(Pdf, _almacen.Objetos[guardado.ClaveObjeto]);
        Assert.Contains(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.AdjuntoSubido && e.EntidadId == guardado.Id);
    }

    [Fact]
    public async Task Mesa_de_partes_adjunta_un_documento_interno_mientras_el_expediente_esta_en_revision()
    {
        var adjunto = await AdjuntarAsync(_mesa, Png, "Foto.png");

        Assert.True(adjunto.EsExito, adjunto.Error?.Codigo);
        Assert.Equal("png", adjunto.Valor.TipoContenido);
    }

    [Fact]
    public async Task Una_oficina_que_no_tiene_el_expediente_recibe_sin_permiso()
    {
        await DerivarASecretariaAsync();

        var adjunto = await AdjuntarAsync(_tesoreria);

        Assert.Equal("sin_permiso", adjunto.Error!.Codigo);
        Assert.DoesNotContain(_repositorio.Adjuntos, a => a.Rol == RolDeAdjunto.Interno);
    }

    [Fact]
    public async Task En_un_estado_que_no_es_de_revision_ni_de_atencion_se_rechaza_con_transicion_no_permitida()
    {
        var adjunto = await AdjuntarAsync(_secretaria); // el expediente sigue en revisión, que es de mesa de partes

        Assert.Equal("sin_permiso", adjunto.Error!.Codigo);
        await DerivarASecretariaAsync();
        typeof(Expediente).GetProperty(nameof(Expediente.Estado))!.GetSetMethod(true)!.Invoke(_expediente, [EstadoDeExpediente.Notificado]);

        var notificado = await AdjuntarAsync(_secretaria);

        Assert.Equal("transicion_no_permitida", notificado.Error!.Codigo);
    }

    [Fact]
    public async Task Un_archivo_que_no_es_pdf_jpg_ni_png_se_rechaza_y_se_audita()
    {
        await DerivarASecretariaAsync();

        var adjunto = await AdjuntarAsync(_secretaria, Encoding.ASCII.GetBytes("esto es solo texto"));

        Assert.Equal("archivo_no_permitido", adjunto.Error!.Codigo);
        Assert.Contains(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.AdjuntoRechazado);
    }

    [Fact]
    public async Task Los_internos_tienen_su_propio_cupo_de_diez_archivos()
    {
        await DerivarASecretariaAsync();
        for (var i = 0; i < 10; i++)
        {
            Assert.True((await AdjuntarAsync(_secretaria, nombre: $"Informe {i}.pdf")).EsExito);
        }

        var undecimo = await AdjuntarAsync(_secretaria);

        Assert.Equal("limite_de_archivos", undecimo.Error!.Codigo);
    }

    [Fact]
    public async Task Los_documentos_del_administrado_no_cuentan_para_el_cupo_de_los_internos()
    {
        await DerivarASecretariaAsync();
        for (var i = 0; i < 10; i++)
        {
            _repositorio.Adjuntos.Add(new Adjunto
            {
                Id = Guid.CreateVersion7(), InstitucionId = Institucion, ExpedienteId = _expediente.Id, Rol = RolDeAdjunto.Requisito,
                NombreOriginalEnClaro = "R.pdf", TipoContenido = "pdf", TamanoBytes = 10, Sha256 = new string('a', 64), ClaveObjeto = $"r/{i}", SubidoEn = Presentado,
            });
        }

        Assert.True((await AdjuntarAsync(_secretaria)).EsExito);
    }

    [Fact]
    public async Task Con_una_version_distinta_responde_conflicto_de_estado()
    {
        await DerivarASecretariaAsync();

        var adjunto = await AdjuntarAsync(_secretaria, version: 99);

        Assert.Equal("conflicto_de_estado", adjunto.Error!.Codigo);
    }

    [Fact]
    public async Task Quien_no_es_personal_de_gestion_recibe_sin_permiso()
    {
        var adjunto = await _gestion.AdjuntarDocumentoInternoAsync(
            Guid.NewGuid(), Roles.AdministradorDeInstitucion, _expediente.Id, "I.pdf", Pdf, null, Ct);

        Assert.Equal("sin_permiso", adjunto.Error!.Codigo);
    }
}
