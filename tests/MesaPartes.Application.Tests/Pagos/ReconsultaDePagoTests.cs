using MesaPartes.Application.Pagos;
using MesaPartes.Application.Tests.Presentacion;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Pagos;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Pagos;

/// <summary>
/// T508 (enmienda 32, FR-321, FR-219, SC-202, SC-203): «Actualizar estado» consulta a Mercado Pago con la credencial de la
/// institución, aplica el resultado por el procesamiento idempotente del webhook y, si Mercado Pago no responde, devuelve
/// <c>pago_no_disponible</c> sin cambiar nada.
/// </summary>
public sealed class ReconsultaDePagoTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid Area = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);
    private const string Token = "APP_USR-123456-token-de-la-institucion";

    private readonly RepositorioDePagosFalso _repositorio = new();
    private readonly PasarelaFalsa _pasarela = new();
    private readonly BandejaFalsa _bandeja = new();
    private readonly AuditoriaDePresentacionFalsa _auditoria = new();
    private readonly Guid _solicitante = Guid.NewGuid();
    private readonly ServicioDePagos _pagos;
    private readonly ReconsultaDePago _reconsulta;
    private readonly Expediente _expediente;

    public ReconsultaDePagoTests()
    {
        var reloj = new RelojDePresentacion(Ahora);
        var contexto = new ContextoDePresentacionFalso(Institucion);
        _pagos = new ServicioDePagos(_repositorio, _pasarela, new EnlacesDePagoFalsos(), _auditoria, reloj);
        var procesador = new ProcesadorDeNotificacionesDePago(
            _repositorio, _pasarela, new CalendarioFalso(), new GeneradorDeCodigosFalso(), _bandeja, _auditoria, contexto, reloj);
        _reconsulta = new ReconsultaDePago(_repositorio, procesador, _pagos);
        _repositorio.Credenciales = CredencialesDePago.Crear(Institucion, ModoDePago.Prueba, Token, "secreto", Guid.NewGuid(), Ahora).Valor;
        _repositorio.EventosDeAuditoria = () => _auditoria.Eventos.Count;
        var tramite = Tramite.Crear(Institucion, "Certificado de estudios", "Certificado.", Dinero.Crear(25.50m).Valor, 3, Area,
            [new NuevoRequisito("Solicitud", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre)],
            [new NuevoPaso(Area, AccionDePaso.RevisarRequisitos)]).Valor;
        var horario = HorarioDeAtencion.Crear([.. Enumerable.Range(1, 5).Select(d => new TramoDeAtencion(d, new TimeOnly(8, 0), new TimeOnly(17, 0)))]).Valor;
        _expediente = Expediente.Presentar(Institucion, NumeroDeExpediente.Crear(2026, 31), TramiteCongelado.Desde(tramite), _solicitante,
            Guid.NewGuid(), Ahora.AddHours(-1), horario, new HashSet<DateOnly>()).Valor.Expediente;
        _repositorio.Agregar(_expediente);
    }

    private async Task<Pago> PagoIniciadoAsync()
    {
        var iniciado = await _pagos.IniciarAsync(_solicitante, _expediente.Id, CancellationToken.None);
        Assert.True(iniciado.EsExito, iniciado.Error?.Codigo);
        return _repositorio.Pagos.Single(p => p.Id == iniciado.Valor.PagoId);
    }

    private void Informar(Pago pago, string status, string? detalle)
        => _pasarela.Ordenes[pago.OrdenId!] = new OrdenConsultada(pago.OrdenId!, status, detalle, pago.Referencia, pago.Monto.Monto, "PEN", "PAY1", "credit_card");

    [Fact]
    public async Task Aplica_la_aprobacion_con_la_credencial_de_la_institucion_y_devuelve_el_estado_aprobado()
    {
        var pago = await PagoIniciadoAsync();
        Informar(pago, "processed", "accredited");

        var resultado = await _reconsulta.ReconsultarAsync(_solicitante, _expediente.Id, CancellationToken.None);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        Assert.Equal(EstadoDePago.Aprobado, pago.Estado);
        Assert.Equal(EstadoDePago.Aprobado, resultado.Valor.Estado);
        Assert.Equal(Token, Assert.Single(_pasarela.TokensDeConsulta));
    }

    [Fact]
    public async Task Repetir_la_consulta_con_la_orden_ya_aprobada_no_duplica_la_constancia_ni_el_pago()
    {
        var pago = await PagoIniciadoAsync();
        Informar(pago, "processed", "accredited");
        await _reconsulta.ReconsultarAsync(_solicitante, _expediente.Id, CancellationToken.None);

        var otra = await _reconsulta.ReconsultarAsync(_solicitante, _expediente.Id, CancellationToken.None);

        Assert.True(otra.EsExito);
        Assert.Single(_repositorio.Constancias);
        Assert.Single(_repositorio.Pagos);
        Assert.Single(_repositorio.Eventos);
    }

    [Fact]
    public async Task Si_Mercado_Pago_no_responde_devuelve_pago_no_disponible_y_no_cambia_nada()
    {
        var pago = await PagoIniciadoAsync();
        Informar(pago, "processed", "accredited");
        _pasarela.Caida = true;

        var resultado = await _reconsulta.ReconsultarAsync(_solicitante, _expediente.Id, CancellationToken.None);

        Assert.True(resultado.EsFallo);
        Assert.Equal("pago_no_disponible", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.ServicioNoDisponible, resultado.Error.Tipo);
        Assert.Equal(EstadoDePago.Pendiente, pago.Estado);
        Assert.Empty(_repositorio.Constancias);
        Assert.Empty(_repositorio.Eventos);
    }

    [Fact]
    public async Task Un_expediente_de_otra_persona_no_se_consulta_a_Mercado_Pago()
    {
        var pago = await PagoIniciadoAsync();
        Informar(pago, "processed", "accredited");

        var resultado = await _reconsulta.ReconsultarAsync(Guid.NewGuid(), _expediente.Id, CancellationToken.None);

        Assert.True(resultado.EsFallo);
        Assert.Empty(_pasarela.TokensDeConsulta);
        Assert.Equal(EstadoDePago.Pendiente, pago.Estado);
    }

    [Fact]
    public async Task Sin_ningun_intento_no_consulta_a_Mercado_Pago_y_devuelve_el_estado_guardado()
    {
        var resultado = await _reconsulta.ReconsultarAsync(_solicitante, _expediente.Id, CancellationToken.None);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        Assert.Empty(_pasarela.TokensDeConsulta);
    }
}
