using MesaPartes.Application.Administracion;
using MesaPartes.Application.Plazos;
using MesaPartes.Application.Tests.Presentacion;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Plazos;

/// <summary>
/// T361 (enmienda 9, FR-276, R-223): recálculo único e idempotente de los plazos guardados de la institución del contexto. Solo
/// cambia los expedientes cuyo vencimiento difiere con la regla vigente, audita cada cambio con la fecha anterior y la nueva y
/// una segunda corrida no hace nada.
/// </summary>
public sealed class RecalculoDePlazosTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid Area = Guid.NewGuid();
    private static readonly DateTimeOffset Presentado = new(2026, 9, 1, 15, 0, 0, TimeSpan.Zero); // martes 01/09/2026, 10:00 en Lima

    private readonly RepositorioDeRecalculoFalso _repositorio = new();
    private readonly CalendarioFalso _calendario = new();
    private readonly AuditoriaDePresentacionFalsa _auditoria = new();
    private readonly RecalculoDePlazos _recalculo;

    public RecalculoDePlazosTests() => _recalculo = new RecalculoDePlazos(_repositorio, _calendario, _auditoria);

    private Expediente Presentar(int dias)
    {
        var tramite = Tramite.Crear(Institucion, $"Trámite de {dias} días", "Prueba.", Dinero.Crear(0m).Valor, dias, Area,
            [new NuevoRequisito("Solicitud", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre)],
            [new NuevoPaso(Area, AccionDePaso.RevisarRequisitos)]).Valor;
        var expediente = Expediente.Presentar(Institucion, NumeroDeExpediente.Crear(2026, dias), TramiteCongelado.Desde(tramite), Guid.NewGuid(),
            Guid.NewGuid(), Presentado, _calendario.Calendario.Horario, new HashSet<DateOnly>()).Valor.Expediente;
        _repositorio.Expedientes.Add(expediente);
        return expediente;
    }

    private void AgregarDiaInhabil(DateOnly dia)
        => _calendario.Calendario = new CalendarioDeLaInstitucion(_calendario.Calendario.Horario, new HashSet<DateOnly>(_calendario.Calendario.DiasInhabiles) { dia });

    [Fact]
    public async Task Solo_cambia_y_audita_los_expedientes_cuyo_vencimiento_difiere()
    {
        var corto = Presentar(1);  // vence el 02/09, antes del día inhábil
        var largo = Presentar(3);  // vence el 04/09, cruza el día inhábil
        var vencimientoDelCorto = corto.VenceEn;
        AgregarDiaInhabil(new DateOnly(2026, 9, 3));

        var cambiados = await _recalculo.RecalcularAsync(CancellationToken.None);

        Assert.Equal(1, cambiados);
        Assert.Equal(vencimientoDelCorto, corto.VenceEn);
        Assert.Equal(new DateTimeOffset(2026, 9, 7, 22, 0, 0, TimeSpan.Zero), largo.VenceEn);
        var evento = Assert.Single(_auditoria.Eventos);
        Assert.Equal(CatalogoDeAcciones.PlazoRecalculado, evento.Accion);
        Assert.Equal(ResultadoDeAuditoria.Exito, evento.Resultado);
        Assert.Equal("expediente", evento.EntidadTipo);
        Assert.Equal(largo.Id, evento.EntidadId);
        Assert.Equal(Expediente.RolDelSistema, evento.ActorRol);
        Assert.Contains("04/09/2026", evento.Motivo, StringComparison.Ordinal);
        Assert.Contains("07/09/2026", evento.Motivo, StringComparison.Ordinal);
        Assert.Equal(1, _repositorio.Guardados);
    }

    [Fact]
    public async Task Una_segunda_corrida_no_cambia_ni_audita_nada()
    {
        Presentar(3);
        AgregarDiaInhabil(new DateOnly(2026, 9, 3));
        await _recalculo.RecalcularAsync(CancellationToken.None);
        _auditoria.Eventos.Clear();

        var cambiados = await _recalculo.RecalcularAsync(CancellationToken.None);

        Assert.Equal(0, cambiados);
        Assert.Empty(_auditoria.Eventos);
    }

    [Fact]
    public async Task Sin_horario_no_cambia_nada_ni_falla()
    {
        var expediente = Presentar(3);
        var vence = expediente.VenceEn;
        _calendario.Calendario = new CalendarioDeLaInstitucion(HorarioDeAtencion.Crear([]).Valor, new HashSet<DateOnly>());

        var cambiados = await _recalculo.RecalcularAsync(CancellationToken.None);

        Assert.Equal(0, cambiados);
        Assert.Equal(vence, expediente.VenceEn);
        Assert.Empty(_auditoria.Eventos);
    }

    private sealed class RepositorioDeRecalculoFalso : IRepositorioDeRecalculoDePlazos
    {
        public List<Expediente> Expedientes { get; } = [];

        public int Guardados { get; private set; }

        public Task<IReadOnlyList<Expediente>> ExpedientesConPlazoEnCursoAsync(CancellationToken cancelacion)
            => Task.FromResult<IReadOnlyList<Expediente>>(Expedientes);

        public Task GuardarCambiosAsync(CancellationToken cancelacion)
        {
            Guardados++;
            return Task.CompletedTask;
        }
    }
}
