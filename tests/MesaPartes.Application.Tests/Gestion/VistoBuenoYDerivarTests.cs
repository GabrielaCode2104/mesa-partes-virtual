using System.Text;
using MesaPartes.Application.Gestion;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Tests.Presentacion;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Firmas;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Gestion;

/// <summary>
/// T491 (enmienda 32, FR-313, FR-314, FR-236, FR-232): en un paso de visto bueno la oficina da su visto bueno y deriva al siguiente
/// paso en la misma operación; «Enviar a aprobación» solo existe en el paso de aprobar y firmar; tras la firma el expediente vuelve
/// a mesa de partes, que es la única que notifica.
/// </summary>
public sealed class VistoBuenoYDerivarTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid AreaMesa = Guid.NewGuid();
    private static readonly Guid AreaSecretaria = Guid.NewGuid();
    private static readonly Guid AreaDireccion = Guid.NewGuid();
    private static readonly Guid AreaTesoreria = Guid.NewGuid();
    private static readonly DateTimeOffset Presentado = new(2026, 9, 1, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ahora = new(2026, 9, 2, 15, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\nresultado\n%%EOF");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly RepositorioDeGestionFalso _repositorio = new();
    private readonly ServicioDeGestion _gestion;
    private readonly ActorDeGestion _mesa = new(Guid.NewGuid(), Roles.MesaDePartes, AreaMesa, "idx-mesa");
    private readonly ActorDeGestion _secretaria = new(Guid.NewGuid(), Roles.ResponsableDeArea, AreaSecretaria, "idx-secretaria");
    private readonly ActorDeGestion _otraDeSecretaria = new(Guid.NewGuid(), Roles.ResponsableDeArea, AreaSecretaria, "idx-otra");
    private readonly ActorDeGestion _responsableDeDireccion = new(Guid.NewGuid(), Roles.ResponsableDeArea, AreaDireccion, "idx-resp-direccion");
    private readonly ActorDeGestion _director = new(Guid.NewGuid(), Roles.Director, AreaDireccion, "idx-director");
    private readonly Expediente _expediente;

    public VistoBuenoYDerivarTests()
    {
        var almacen = new AlmacenDeDocumentosFalso();
        _gestion = new ServicioDeGestion(_repositorio, almacen, new CalendarioFalso(), new BandejaFalsa(), new AuditoriaDePresentacionFalsa(),
            new ContextoDePresentacionFalso(Institucion), new RelojDePresentacion(Ahora), new GeneradorDeCodigosFalso(), OpcionesDeMensajeria.Encendido);
        foreach (var actor in new[] { _mesa, _secretaria, _otraDeSecretaria, _responsableDeDireccion, _director })
        {
            _repositorio.Agregar(actor);
        }

        _repositorio.Areas.AddRange(
        [
            new AreaDeGestionVista(AreaMesa, "Mesa de partes"), new AreaDeGestionVista(AreaSecretaria, "Secretaría académica"),
            new AreaDeGestionVista(AreaDireccion, "Dirección"), new AreaDeGestionVista(AreaTesoreria, "Tesorería"),
        ]);
        _repositorio.Agregar(new ActorDeGestion(Guid.NewGuid(), Roles.ResponsableDeArea, AreaTesoreria, "idx-tesoreria")); // Tesorería tiene quién la atienda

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

    private async Task LlevarAAsync(Guid? area, ActorDeGestion quienToma)
    {
        var filas = new[] { new FilaDeVerificacion(_expediente.TramiteCongelado.Requisitos[0].Id.ToString(), true) };
        var entrada = area is null
            ? new EntradaVerificarYDerivar(1, filas, null, null, null, null)
            : new EntradaVerificarYDerivar(1, filas, area, null, null, "Caso directo.");
        Assert.True((await _gestion.VerificarYDerivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, entrada, Ct)).EsExito);
        Assert.True((await _gestion.TomarAsync(quienToma.Id, quienToma.Rol, _expediente.Id, _expediente.Version, Ct)).EsExito);
    }

    private Task<Resultado<ExpedienteDeGestionVista>> DarVistoBuenoAsync(ActorDeGestion actor, Guid? destino = null, string? motivo = null)
        => _gestion.DarVistoBuenoYDerivarAsync(actor.Id, actor.Rol, _expediente.Id, new EntradaVistoBuenoYDerivar(_expediente.Version, destino, motivo), Ct);

    [Fact]
    public async Task El_visto_bueno_deriva_al_siguiente_paso_sin_desvio_y_sin_pedir_motivo()
    {
        await LlevarAAsync(null, _secretaria);

        var vista = await DarVistoBuenoAsync(_secretaria);

        Assert.True(vista.EsExito, vista.Error?.Codigo);
        Assert.Equal(EstadoDeExpediente.Derivado, _expediente.Estado);
        Assert.Equal(AreaDireccion, _expediente.AreaActualId);
        Assert.Null(_expediente.PersonaAsignadaId);
        Assert.Equal(3, _expediente.PasoRutaActual);
        var visto = _repositorio.Movimientos.Single(m => m.Accion == AccionDeMovimiento.VistoBuenoDado);
        Assert.Equal(_secretaria.Id, visto.ActorId);
        Assert.Equal("Visto bueno de Rosa Pérez, Responsable de área, Secretaría académica", visto.Comentario); // T495 (FR-326)
        Assert.Equal(Ahora, visto.OcurridoEn);
        var derivado = _repositorio.Movimientos.Last(m => m.Accion == AccionDeMovimiento.Derivado);
        Assert.False(derivado.EsDesvio);
        Assert.Equal(AreaSecretaria, derivado.AreaOrigenId);
        Assert.Equal(AreaDireccion, derivado.AreaDestinoId);
        Assert.Equal(visto.Secuencia + 1, derivado.Secuencia);
    }

    [Fact]
    public async Task Con_otro_destino_es_desvio_y_exige_motivo()
    {
        await LlevarAAsync(null, _secretaria);

        var sinMotivo = await DarVistoBuenoAsync(_secretaria, AreaTesoreria);
        var conMotivo = await DarVistoBuenoAsync(_secretaria, AreaTesoreria, "Falta el informe de Tesorería.");

        Assert.Equal("validacion", sinMotivo.Error!.Codigo);
        Assert.True(conMotivo.EsExito, conMotivo.Error?.Codigo);
        Assert.Equal(AreaTesoreria, _expediente.AreaActualId);
        Assert.True(_repositorio.Movimientos.Last(m => m.Accion == AccionDeMovimiento.Derivado).EsDesvio);
    }

    [Fact]
    public async Task Solo_quien_tomo_el_expediente_da_el_visto_bueno()
    {
        await LlevarAAsync(null, _secretaria);

        var deOtra = await DarVistoBuenoAsync(_otraDeSecretaria);
        var deOtraArea = await DarVistoBuenoAsync(_responsableDeDireccion);

        Assert.Equal("sin_permiso", deOtra.Error!.Codigo);
        Assert.Equal("sin_permiso", deOtraArea.Error!.Codigo);
        Assert.DoesNotContain(_repositorio.Movimientos, m => m.Accion == AccionDeMovimiento.VistoBuenoDado);
    }

    [Fact]
    public async Task En_el_paso_de_aprobar_y_firmar_no_hay_visto_bueno()
    {
        await LlevarAAsync(AreaDireccion, _responsableDeDireccion);

        var vista = await DarVistoBuenoAsync(_responsableDeDireccion);

        Assert.Equal("transicion_no_permitida", vista.Error!.Codigo);
    }

    [Fact]
    public async Task Enviar_a_aprobacion_solo_se_acepta_en_el_paso_de_aprobar_y_firmar()
    {
        await LlevarAAsync(null, _secretaria);
        _repositorio.Adjuntos.Add(Domain.Documentos.Adjunto.DeRespuesta(
            Institucion, _expediente.Id, "R.pdf", Domain.Documentos.ReglasDeDocumentos.Validar(Pdf).Valor, Ahora));

        var enSecretaria = await _gestion.EnviarAAprobacionAsync(_secretaria.Id, _secretaria.Rol, _expediente.Id, _expediente.Version, Ct);

        Assert.Equal("transicion_no_permitida", enSecretaria.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.EnAtencion, _expediente.Estado);
    }

    [Fact]
    public async Task Tras_firmar_el_expediente_vuelve_a_mesa_de_partes_y_solo_ella_notifica()
    {
        await LlevarAAsync(null, _secretaria);
        Assert.True((await DarVistoBuenoAsync(_secretaria)).EsExito);
        Assert.True((await _gestion.TomarAsync(_director.Id, _director.Rol, _expediente.Id, _expediente.Version, Ct)).EsExito);
        Assert.True((await _gestion.AdjuntarRespuestaAsync(_director.Id, _director.Rol, _expediente.Id, "R.pdf", Pdf, null, Ct)).EsExito);
        Assert.True((await _gestion.EnviarAAprobacionAsync(_director.Id, _director.Rol, _expediente.Id, _expediente.Version, Ct)).EsExito);
        var resuelto = await _gestion.ResolverAsync(_director.Id, _director.Rol, _expediente.Id,
            new EntradaResolver(_expediente.Version, ResultadoDeFirma.Aprobado, null), Ct);
        Assert.True(resuelto.EsExito, resuelto.Error?.Codigo);

        Assert.Equal(AreaMesa, _expediente.AreaActualId);
        var deSecretaria = await _gestion.NotificarAsync(_secretaria.Id, _secretaria.Rol, _expediente.Id, _expediente.Version, Ct);
        Assert.Equal("sin_permiso", deSecretaria.Error!.Codigo);
    }
}
