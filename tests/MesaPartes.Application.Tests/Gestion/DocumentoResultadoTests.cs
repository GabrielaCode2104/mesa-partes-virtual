using System.Text;
using MesaPartes.Application.Gestion;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Tests.Presentacion;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Gestion;

/// <summary>
/// T489 (enmienda 32, FR-312, FR-239): el documento resultado lo emite y sube Dirección (el área del paso «Aprobar y firmar»: su
/// responsable o el director). El director revisa el legajo y aprueba y firma, devuelve para corregir o pide un complemento a una
/// oficina antes de firmar. Pedir un complemento es de él y queda marcado en la hoja de ruta.
/// </summary>
public sealed class DocumentoResultadoTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid AreaMesa = Guid.NewGuid();
    private static readonly Guid AreaSecretaria = Guid.NewGuid();
    private static readonly Guid AreaDireccion = Guid.NewGuid();
    private static readonly DateTimeOffset Presentado = new(2026, 9, 1, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ahora = new(2026, 9, 2, 15, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\nresultado\n%%EOF");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly RepositorioDeGestionFalso _repositorio = new();
    private readonly AlmacenDeDocumentosFalso _almacen = new();
    private readonly ServicioDeGestion _gestion;
    private readonly ActorDeGestion _mesa = new(Guid.NewGuid(), Roles.MesaDePartes, AreaMesa, "idx-mesa");
    private readonly ActorDeGestion _secretaria = new(Guid.NewGuid(), Roles.ResponsableDeArea, AreaSecretaria, "idx-secretaria");
    private readonly ActorDeGestion _responsableDeDireccion = new(Guid.NewGuid(), Roles.ResponsableDeArea, AreaDireccion, "idx-resp-direccion");
    private readonly ActorDeGestion _director = new(Guid.NewGuid(), Roles.Director, AreaDireccion, "idx-director");
    private readonly Expediente _expediente;

    public DocumentoResultadoTests()
    {
        _gestion = new ServicioDeGestion(_repositorio, _almacen, new CalendarioFalso(), new BandejaFalsa(), new AuditoriaDePresentacionFalsa(),
            new ContextoDePresentacionFalso(Institucion), new RelojDePresentacion(Ahora), new GeneradorDeCodigosFalso(), OpcionesDeMensajeria.Encendido);
        foreach (var actor in new[] { _mesa, _secretaria, _responsableDeDireccion, _director })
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

    /// <summary>Mesa de partes deriva al área indicada (a Dirección es un desvío con motivo) y esa área toma el expediente.</summary>
    private async Task LlevarAAsync(Guid area, ActorDeGestion quienToma)
    {
        var filas = new[] { new FilaDeVerificacion(_expediente.TramiteCongelado.Requisitos[0].Id.ToString(), true) };
        var entrada = area == AreaSecretaria
            ? new EntradaVerificarYDerivar(1, filas, null, null, null, null)
            : new EntradaVerificarYDerivar(1, filas, area, null, null, "Caso directo a Dirección.");
        Assert.True((await _gestion.VerificarYDerivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, entrada, Ct)).EsExito);
        Assert.True((await _gestion.TomarAsync(quienToma.Id, quienToma.Rol, _expediente.Id, _expediente.Version, Ct)).EsExito);
    }

    private Task<Resultado<Application.Presentacion.AdjuntoVista>> SubirResultadoAsync(ActorDeGestion actor)
        => _gestion.AdjuntarRespuestaAsync(actor.Id, actor.Rol, _expediente.Id, "Constancia.pdf", Pdf, null, Ct);

    [Fact]
    public async Task El_responsable_del_area_del_paso_aprobar_y_firmar_sube_el_documento_resultado()
    {
        await LlevarAAsync(AreaDireccion, _responsableDeDireccion);

        var adjunto = await SubirResultadoAsync(_responsableDeDireccion);

        Assert.True(adjunto.EsExito, adjunto.Error?.Codigo);
        Assert.Equal("respuesta", adjunto.Valor.Rol);
    }

    [Fact]
    public async Task El_director_sube_el_documento_resultado()
    {
        await LlevarAAsync(AreaDireccion, _director);

        Assert.True((await SubirResultadoAsync(_director)).EsExito);
    }

    [Fact]
    public async Task Una_oficina_intermedia_no_emite_el_documento_resultado_aunque_tenga_el_expediente()
    {
        await LlevarAAsync(AreaSecretaria, _secretaria);

        var adjunto = await SubirResultadoAsync(_secretaria);

        Assert.Equal("sin_permiso", adjunto.Error!.Codigo);
        Assert.DoesNotContain(_repositorio.Adjuntos, a => a.Rol == "respuesta");
    }

    private async Task PonerParaAprobacionAsync()
    {
        await LlevarAAsync(AreaDireccion, _responsableDeDireccion);
        Assert.True((await SubirResultadoAsync(_responsableDeDireccion)).EsExito);
        Assert.True((await _gestion.EnviarAAprobacionAsync(
            _responsableDeDireccion.Id, _responsableDeDireccion.Rol, _expediente.Id, _expediente.Version, Ct)).EsExito);
    }

    [Fact]
    public async Task El_director_pide_un_complemento_y_la_hoja_de_ruta_lo_marca()
    {
        await PonerParaAprobacionAsync();

        var devuelto = await _gestion.DevolverAsync(
            _director.Id, _director.Rol, _expediente.Id, new EntradaConMotivo(_expediente.Version, "Falta el informe de Tesorería.", "complemento"), Ct);

        Assert.True(devuelto.EsExito, devuelto.Error?.Codigo);
        Assert.Equal(EstadoDeExpediente.EnAtencion, devuelto.Valor.Estado);
        Assert.Equal("complemento_solicitado", devuelto.Valor.Movimientos[^1].Accion);
    }

    [Fact]
    public async Task El_director_devuelve_para_corregir_sin_marcar_complemento()
    {
        await PonerParaAprobacionAsync();

        var devuelto = await _gestion.DevolverAsync(
            _director.Id, _director.Rol, _expediente.Id, new EntradaConMotivo(_expediente.Version, "Corrija el resultado."), Ct);

        Assert.True(devuelto.EsExito, devuelto.Error?.Codigo);
        Assert.Equal("devuelto", devuelto.Valor.Movimientos[^1].Accion);
    }

    [Fact]
    public async Task Pedir_un_complemento_es_solo_del_director_y_un_tipo_desconocido_se_rechaza()
    {
        await LlevarAAsync(AreaDireccion, _responsableDeDireccion);

        var delResponsable = await _gestion.DevolverAsync(
            _responsableDeDireccion.Id, _responsableDeDireccion.Rol, _expediente.Id, new EntradaConMotivo(_expediente.Version, "Falta un informe.", "complemento"), Ct);
        var desconocido = await _gestion.DevolverAsync(
            _responsableDeDireccion.Id, _responsableDeDireccion.Rol, _expediente.Id, new EntradaConMotivo(_expediente.Version, "Falta un informe.", "otro"), Ct);

        Assert.Equal("sin_permiso", delResponsable.Error!.Codigo);
        Assert.Equal("validacion", desconocido.Error!.Codigo);
    }
}
