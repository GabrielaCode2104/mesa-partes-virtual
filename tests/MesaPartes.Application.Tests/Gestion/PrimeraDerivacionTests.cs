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
/// T517 (enmienda 33, FR-328, FR-314, FR-293): con una ruta cuyo primer paso no es el de mesa de partes, verificar y derivar sin
/// destino va a ese primer paso, el origen es mesa de partes y no es un desvío. Una oficina sin personal sigue sin recibir el
/// expediente, también como paso sugerido.
/// </summary>
public sealed class PrimeraDerivacionTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid AreaMesa = Guid.NewGuid();
    private static readonly Guid AreaSecretaria = Guid.NewGuid();
    private static readonly Guid AreaDireccion = Guid.NewGuid();
    private static readonly DateTimeOffset Presentado = new(2026, 9, 1, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ahora = new(2026, 9, 2, 15, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly RepositorioDeGestionFalso _repositorio = new();
    private readonly ServicioDeGestion _gestion;
    private readonly ActorDeGestion _mesa = new(Guid.NewGuid(), Roles.MesaDePartes, AreaMesa, "idx-mesa");
    private readonly Expediente _expediente;

    public PrimeraDerivacionTests()
    {
        _gestion = new ServicioDeGestion(_repositorio, new AlmacenDeDocumentosFalso(), new CalendarioFalso(), new BandejaFalsa(),
            new AuditoriaDePresentacionFalsa(), new ContextoDePresentacionFalso(Institucion), new RelojDePresentacion(Ahora),
            new GeneradorDeCodigosFalso(), OpcionesDeMensajeria.Encendido);
        _repositorio.Agregar(_mesa);
        _repositorio.Agregar(new ActorDeGestion(Guid.NewGuid(), Roles.ResponsableDeArea, AreaSecretaria, "idx-secretaria"));
        _repositorio.Agregar(new ActorDeGestion(Guid.NewGuid(), Roles.Director, AreaDireccion, "idx-director"));

        // La ruta empieza en Secretaría: no pasa por el paso «Revisar requisitos» de mesa de partes.
        var tramite = Tramite.Crear(Institucion, "Constancia de estudios", "Constancia.", Dinero.Crear(0m).Valor, 10, AreaSecretaria,
            [new NuevoRequisito("Solicitud dirigida al director", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre)],
            [
                new NuevoPaso(AreaSecretaria, AccionDePaso.RevisarVistoBueno),
                new NuevoPaso(AreaDireccion, AccionDePaso.AprobarFirmar),
                new NuevoPaso(AreaMesa, AccionDePaso.Notificar),
            ]).Valor;
        var horario = HorarioDeAtencion.Crear([.. Enumerable.Range(1, 5).Select(d => new TramoDeAtencion(d, new TimeOnly(8, 0), new TimeOnly(17, 0)))]).Valor;
        _expediente = Expediente.Presentar(Institucion, NumeroDeExpediente.Crear(2026, 9), TramiteCongelado.Desde(tramite), Guid.NewGuid(),
            Guid.NewGuid(), Presentado, horario, new HashSet<DateOnly>()).Valor.Expediente;
        _repositorio.Agregar(new ExpedienteParaGestion(_expediente, "idx-solicitante", "idx-beneficiario", RelacionConElBeneficiario.Propio, "rosa@ejemplo.pe"));
    }

    private EntradaVerificarYDerivar Entrada(Guid? areaId = null, string? motivo = null)
        => new(1, [new FilaDeVerificacion(_expediente.TramiteCongelado.Requisitos[0].Id.ToString(), true)], areaId, null, null, motivo);

    [Fact]
    public async Task Sin_destino_deriva_al_primer_paso_de_la_ruta_desde_mesa_de_partes_y_no_marca_desvio()
    {
        var resultado = await _gestion.VerificarYDerivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, Entrada(), Ct);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        var derivado = Assert.Single(_repositorio.Movimientos, m => m.Accion == AccionDeMovimiento.Derivado);
        Assert.False(derivado.EsDesvio);
        Assert.Equal(AreaMesa, derivado.AreaOrigenId);
        Assert.Equal(AreaSecretaria, derivado.AreaDestinoId);
        Assert.Equal(AreaSecretaria, _expediente.AreaActualId);
    }

    [Fact]
    public async Task Elegir_otra_oficina_distinta_del_primer_paso_se_marca_como_desvio_con_su_motivo()
    {
        var resultado = await _gestion.VerificarYDerivarAsync(
            _mesa.Id, _mesa.Rol, _expediente.Id, Entrada(AreaDireccion, "Dirección lo atiende primero."), Ct);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        Assert.True(Assert.Single(_repositorio.Movimientos, m => m.Accion == AccionDeMovimiento.Derivado).EsDesvio);
    }

    [Fact]
    public async Task Si_el_primer_paso_es_de_un_area_sin_personal_no_se_deriva_y_responde_area_sin_personal()
    {
        _repositorio.Actores.Clear();
        _repositorio.Agregar(_mesa);

        var resultado = await _gestion.VerificarYDerivarAsync(_mesa.Id, _mesa.Rol, _expediente.Id, Entrada(), Ct);

        Assert.Equal("area_sin_personal", resultado.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.EnRevision, _expediente.Estado);
    }
}
