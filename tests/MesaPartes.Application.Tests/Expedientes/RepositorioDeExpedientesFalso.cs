using MesaPartes.Application.Expedientes;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Pagos;

namespace MesaPartes.Application.Tests.Expedientes;

/// <summary>Repositorio de expedientes en memoria para las pruebas de <see cref="ServicioDeMisExpedientes"/> (T363, T366).</summary>
internal sealed class RepositorioDeExpedientesFalso : IRepositorioDeExpedientes
{
    public List<Expediente> Expedientes { get; } = [];

    public List<Constancia> Constancias { get; } = [];

    public HashSet<Guid> ConPagoEnCurso { get; } = [];

    public List<Pago> Pagos { get; } = [];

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

    public Task<IReadOnlyList<Constancia>> ConstanciasAsync(Guid expedienteId, CancellationToken cancelacion)
        => Task.FromResult<IReadOnlyList<Constancia>>([.. Constancias.Where(c => c.ExpedienteId == expedienteId)]);

    public Task<IReadOnlyList<ConstanciaDeExpediente>> ConstanciasDelSolicitanteAsync(Guid solicitanteId, CancellationToken cancelacion)
        => Task.FromResult<IReadOnlyList<ConstanciaDeExpediente>>([
            .. from c in Constancias
               join e in Expedientes on c.ExpedienteId equals e.Id
               where e.SolicitanteId == solicitanteId
               select new ConstanciaDeExpediente(c, e)]);

    public Task<Constancia?> ConstanciaAsync(Guid id, CancellationToken cancelacion) => Task.FromResult(Constancias.SingleOrDefault(c => c.Id == id));

    public Task<IReadOnlyDictionary<Guid, Pago>> PagosAsync(IReadOnlyCollection<Guid> pagoIds, CancellationToken cancelacion)
        => Task.FromResult<IReadOnlyDictionary<Guid, Pago>>(Pagos.Where(p => pagoIds.Contains(p.Id)).ToDictionary(p => p.Id));

    public Task<Adjunto?> AdjuntoAsync(Guid expedienteId, Guid adjuntoId, CancellationToken cancelacion) => Task.FromResult<Adjunto?>(null);

    /// <summary>Observaciones visibles; las pruebas de subsanación comparten la lista del repositorio de gestión (T288).</summary>
    public List<Observacion> Observaciones { get; set; } = [];

    public Task<Observacion?> ObservacionPendienteAsync(Guid expedienteId, CancellationToken cancelacion)
        => Task.FromResult(Observaciones.LastOrDefault(o => o.ExpedienteId == expedienteId && o.Estado == EstadoDeObservacion.Pendiente));

    public Task<string> NombreDeInstitucionAsync(CancellationToken cancelacion) => Task.FromResult("Colegio de Prueba");

    public Task GuardarCambiosAsync(CancellationToken cancelacion) => Task.CompletedTask;
}
