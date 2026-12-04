using MesaPartes.Application.Expedientes;
using MesaPartes.Application.Pagos;
using MesaPartes.Application.Tests.Presentacion;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Pagos;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Expedientes;

/// <summary>
/// T366 (enmienda 9, FR-280): la pestaña Documentos de la casilla lista las constancias de todos los expedientes del titular, de la
/// más reciente a la más antigua, con el número y el identificador de su expediente para enlazar al seguimiento. Nunca las de otro.
/// </summary>
public sealed class MisConstanciasTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid Area = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2026, 12, 3, 15, 0, 0, TimeSpan.Zero);

    private readonly RepositorioDeExpedientesFalso _repositorio = new();
    private readonly ServicioDeMisExpedientes _servicio;
    private readonly Guid _titular = Guid.NewGuid();

    public MisConstanciasTests()
        => _servicio = new ServicioDeMisExpedientes(
            _repositorio, new AlmacenDeDocumentosFalso(), new AuditoriaDePresentacionFalsa(), new ContextoDePresentacionFalso(Institucion),
            new RelojDePresentacion(Ahora));

    private Expediente Presentar(Guid solicitante)
    {
        var tramite = Tramite.Crear(Institucion, "Certificado de estudios", "Certificado.", Dinero.Crear(25m).Valor, 3, Area,
            [new NuevoRequisito("Solicitud", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre)],
            [new NuevoPaso(Area, AccionDePaso.RevisarRequisitos)]).Valor;
        var horario = HorarioDeAtencion.Crear([.. Enumerable.Range(1, 5).Select(d => new TramoDeAtencion(d, new TimeOnly(8, 0), new TimeOnly(17, 0)))]).Valor;
        var expediente = Expediente.Presentar(Institucion, NumeroDeExpediente.Crear(2026, _repositorio.Expedientes.Count + 1), TramiteCongelado.Desde(tramite),
            solicitante, Guid.NewGuid(), Ahora.AddDays(-3), horario, new HashSet<DateOnly>()).Valor.Expediente;
        _repositorio.Expedientes.Add(expediente);
        return expediente;
    }

    private Constancia Emitir(Expediente expediente, string tipo, DateTimeOffset emitidaEn)
    {
        var constancia = Constancia.Emitir(Institucion, expediente.Id, new ContenidoDeConstancia(
            tipo, NumeroDeExpediente.Crear(expediente.Anio, expediente.Numero), emitidaEn, Institucion, expediente.TramiteCongelado.Nombre, null, "ZZZZ1234YYYY"), null);
        _repositorio.Constancias.Add(constancia);
        return constancia;
    }

    [Fact]
    public async Task Lista_las_constancias_del_titular_de_la_mas_reciente_a_la_mas_antigua_con_su_expediente()
    {
        var primero = Presentar(_titular);
        var segundo = Presentar(_titular);
        var ajeno = Presentar(Guid.NewGuid());
        var presentacion = Emitir(primero, TipoDeConstancia.Presentacion, Ahora.AddDays(-3));
        var pago = Emitir(primero, TipoDeConstancia.Pago, Ahora.AddDays(-1));
        var otra = Emitir(segundo, TipoDeConstancia.Presentacion, Ahora.AddDays(-2));
        Emitir(ajeno, TipoDeConstancia.Presentacion, Ahora);

        var constancias = await _servicio.MisConstanciasAsync(_titular, CancellationToken.None);

        Assert.Equal([pago.Id, otra.Id, presentacion.Id], constancias.Select(c => c.Id));
        Assert.Equal([primero.Id, segundo.Id, primero.Id], constancias.Select(c => c.ExpedienteId));
        Assert.Equal(["pago", "presentacion", "presentacion"], constancias.Select(c => c.Tipo));
        Assert.Equal(segundo.NumeroVisible, constancias[1].NumeroExpediente);
        Assert.All(constancias, c => Assert.Equal("Colegio de Prueba", c.Institucion));
        Assert.All(constancias, c => Assert.Equal("ZZZZ-1234-YYYY", c.Codigo));
    }

    [Fact]
    public async Task Sin_expedientes_la_lista_esta_vacia()
    {
        Emitir(Presentar(Guid.NewGuid()), TipoDeConstancia.Presentacion, Ahora);

        Assert.Empty(await _servicio.MisConstanciasAsync(_titular, CancellationToken.None));
    }

    [Fact]
    public async Task Las_constancias_de_un_expediente_tambien_llevan_su_identificador()
    {
        var expediente = Presentar(_titular);
        Emitir(expediente, TipoDeConstancia.Presentacion, Ahora);

        var constancias = (await _servicio.ConstanciasAsync(_titular, expediente.Id, CancellationToken.None)).Valor;

        Assert.Equal(expediente.Id, Assert.Single(constancias).ExpedienteId);
        Assert.Null(constancias[0].Pago);
    }

    [Fact]
    public async Task La_constancia_de_pago_trae_monto_fecha_medio_simple_y_numero_de_operacion()
    {
        // T369 (enmienda 9, FR-283): el pago de la constancia es el de su referencia, sin datos de la tarjeta ni del pagador.
        var expediente = Presentar(_titular);
        var pago = Pago.Iniciar(expediente, ModoDePago.Prueba, Ahora.AddHours(-2)).Valor;
        pago.AsignarOrden("ORD-1");
        pago.Aplicar(TraductorDeEstados.DeOrden("processed", "accredited"), "processed/accredited", "OP-998877", "account_money", Ahora.AddHours(-1));
        _repositorio.Pagos.Add(pago);
        var constancia = Constancia.Emitir(Institucion, expediente.Id, new ContenidoDeConstancia(
            TipoDeConstancia.Pago, NumeroDeExpediente.Crear(expediente.Anio, expediente.Numero), Ahora.AddHours(-1), Institucion,
            expediente.TramiteCongelado.Nombre, pago.Monto, "ZZZZ1234YYYY"), pago.Id);
        _repositorio.Constancias.Add(constancia);

        var vista = (await _servicio.ConstanciaAsync(_titular, constancia.Id, CancellationToken.None)).Valor;
        var enLaLista = Assert.Single(await _servicio.MisConstanciasAsync(_titular, CancellationToken.None));

        var datos = Assert.IsType<PagoAprobadoVista>(vista.Pago);
        Assert.Equal("25.00", datos.Monto);
        Assert.Equal(Ahora.AddHours(-1), datos.AprobadoEn);
        Assert.Equal(MedioDePago.DineroEnCuenta, datos.Medio);
        Assert.Equal("OP-998877", datos.NumeroOperacion);
        Assert.Equal(datos, enLaLista.Pago);
    }
}
