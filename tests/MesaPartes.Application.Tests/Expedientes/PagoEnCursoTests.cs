using MesaPartes.Application.Expedientes;
using MesaPartes.Application.Tests.Presentacion;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Expedientes;

/// <summary>
/// T363 (enmienda 9, FR-278, FR-286): el administrado ve el pago en curso en la lista y en el seguimiento. <c>pagoEnCurso</c> sale
/// del puerto (último intento pendiente con su orden vigente); el paso «Pago» está <c>actual</c> solo con un pago en curso y, si
/// no, <c>pendiente</c>; la nota de un expediente pendiente de pago es «Falta pagar el trámite para que empiece la atención.».
/// </summary>
public sealed class PagoEnCursoTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid Area = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2026, 12, 3, 15, 0, 0, TimeSpan.Zero);

    private readonly RepositorioDeExpedientesFalso _repositorio = new();
    private readonly RelojDePresentacion _reloj = new(Ahora);
    private readonly ServicioDeMisExpedientes _servicio;
    private readonly Guid _solicitante = Guid.NewGuid();

    public PagoEnCursoTests()
        => _servicio = new ServicioDeMisExpedientes(
            _repositorio, new AlmacenDeDocumentosFalso(), new AuditoriaDePresentacionFalsa(), new ContextoDePresentacionFalso(Institucion), _reloj);

    private Expediente Presentar(decimal costo)
    {
        var tramite = Tramite.Crear(Institucion, "Certificado de estudios", "Certificado.", Dinero.Crear(costo).Valor, 3, Area,
            [new NuevoRequisito("Solicitud", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre)],
            [new NuevoPaso(Area, AccionDePaso.RevisarRequisitos)]).Valor;
        var horario = HorarioDeAtencion.Crear([.. Enumerable.Range(1, 5).Select(d => new TramoDeAtencion(d, new TimeOnly(8, 0), new TimeOnly(17, 0)))]).Valor;
        var expediente = Expediente.Presentar(Institucion, NumeroDeExpediente.Crear(2026, _repositorio.Expedientes.Count + 1), TramiteCongelado.Desde(tramite),
            _solicitante, Guid.NewGuid(), Ahora.AddHours(-1), horario, new HashSet<DateOnly>()).Valor.Expediente;
        _repositorio.Expedientes.Add(expediente);
        return expediente;
    }

    [Fact]
    public async Task Con_un_intento_vigente_la_lista_y_el_seguimiento_marcan_el_pago_en_curso_y_el_paso_pago_actual()
    {
        var expediente = Presentar(25.50m);
        _repositorio.ConPagoEnCurso.Add(expediente.Id);

        var lista = await _servicio.ListarAsync(_solicitante, 1, CancellationToken.None);
        var detalle = (await _servicio.ObtenerAsync(_solicitante, expediente.Id, CancellationToken.None)).Valor;

        Assert.True(Assert.Single(lista.Expedientes).PagoEnCurso);
        Assert.True(detalle.Resumen.PagoEnCurso);
        Assert.Equal("actual", detalle.Avance.Single(p => p.Nombre == "Pago").Estado);
        Assert.Equal("hecho", detalle.Avance.Single(p => p.Nombre == "Presentado").Estado);
        Assert.Equal(Ahora, _repositorio.ConsultadoCon);
    }

    [Fact]
    public async Task Sin_intento_vigente_el_paso_pago_queda_pendiente_y_no_hay_pago_en_curso()
    {
        var expediente = Presentar(25.50m);

        var detalle = (await _servicio.ObtenerAsync(_solicitante, expediente.Id, CancellationToken.None)).Valor;

        Assert.False(detalle.Resumen.PagoEnCurso);
        Assert.True(detalle.DebePagar);
        Assert.Equal("pendiente", detalle.Avance.Single(p => p.Nombre == "Pago").Estado);
        Assert.Equal("hecho", detalle.Avance.Single(p => p.Nombre == "Presentado").Estado);
        Assert.DoesNotContain(detalle.Avance, p => p.Estado == "actual");
    }

    [Fact]
    public async Task La_nota_de_un_expediente_pendiente_de_pago_invita_a_pagar_sin_mandar_a_la_casilla()
    {
        Presentar(25.50m);

        var resumen = Assert.Single((await _servicio.ListarAsync(_solicitante, 1, CancellationToken.None)).Expedientes);

        Assert.Equal("Falta pagar el trámite para que empiece la atención.", resumen.Nota);
    }

    [Fact]
    public async Task Un_expediente_gratuito_no_tiene_pago_en_curso_ni_paso_pago()
    {
        var expediente = Presentar(0m);

        var detalle = (await _servicio.ObtenerAsync(_solicitante, expediente.Id, CancellationToken.None)).Valor;

        Assert.False(detalle.Resumen.PagoEnCurso);
        Assert.DoesNotContain(detalle.Avance, p => p.Nombre == "Pago");
        Assert.Equal("actual", detalle.Avance.Single(p => p.Nombre == "Revisión").Estado);
    }

    private sealed class RepositorioDeExpedientesFalso : IRepositorioDeExpedientes
    {
        public List<Expediente> Expedientes { get; } = [];

        public HashSet<Guid> ConPagoEnCurso { get; } = [];

        public DateTimeOffset? ConsultadoCon { get; private set; }

        public Task<(IReadOnlyList<Expediente> Expedientes, int Total)> DelSolicitanteAsync(Guid solicitanteId, int saltar, int tomar, CancellationToken cancelacion)
        {
            var suyos = Expedientes.Where(e => e.SolicitanteId == solicitanteId).ToList();
            return Task.FromResult<(IReadOnlyList<Expediente>, int)>(([.. suyos.Skip(saltar).Take(tomar)], suyos.Count));
        }

        public Task<Expediente?> ExpedienteAsync(Guid id, CancellationToken cancelacion) => Task.FromResult(Expedientes.SingleOrDefault(e => e.Id == id));

        public Task<IReadOnlyDictionary<Guid, BeneficiarioDeExpediente>> BeneficiariosAsync(IReadOnlyCollection<Guid> expedienteIds, CancellationToken cancelacion)
            => Task.FromResult<IReadOnlyDictionary<Guid, BeneficiarioDeExpediente>>(new Dictionary<Guid, BeneficiarioDeExpediente>());

        public Task<IReadOnlyDictionary<Guid, DateTimeOffset>> UltimosMovimientosAsync(IReadOnlyCollection<Guid> expedienteIds, CancellationToken cancelacion)
            => Task.FromResult<IReadOnlyDictionary<Guid, DateTimeOffset>>(new Dictionary<Guid, DateTimeOffset>());

        public Task<IReadOnlySet<Guid>> ConPagoEnCursoAsync(IReadOnlyCollection<Guid> expedienteIds, DateTimeOffset ahora, CancellationToken cancelacion)
        {
            ConsultadoCon = ahora;
            return Task.FromResult<IReadOnlySet<Guid>>(ConPagoEnCurso.Where(expedienteIds.Contains).ToHashSet());
        }

        public Task<IReadOnlyList<Constancia>> ConstanciasAsync(Guid expedienteId, CancellationToken cancelacion) => Task.FromResult<IReadOnlyList<Constancia>>([]);

        public Task<Constancia?> ConstanciaAsync(Guid id, CancellationToken cancelacion) => Task.FromResult<Constancia?>(null);

        public Task<Adjunto?> AdjuntoAsync(Guid expedienteId, Guid adjuntoId, CancellationToken cancelacion) => Task.FromResult<Adjunto?>(null);

        public Task<string> NombreDeInstitucionAsync(CancellationToken cancelacion) => Task.FromResult("Colegio de Prueba");

        public Task GuardarCambiosAsync(CancellationToken cancelacion) => Task.CompletedTask;
    }
}
