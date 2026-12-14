using MesaPartes.Application.Expedientes;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Notificaciones;
using MesaPartes.Domain.Pagos;

namespace MesaPartes.Application.Tests.Expedientes;

/// <summary>Repositorio de expedientes en memoria para las pruebas de <see cref="ServicioDeMisExpedientes"/> (T363, T366).</summary>
internal sealed class RepositorioDeExpedientesFalso : IRepositorioDeExpedientes
{
    public List<Expediente> Expedientes { get; } = [];

    /// <summary>Constancias visibles; las pruebas de subsanación comparten la lista del repositorio de gestión (T406).</summary>
    public List<Constancia> Constancias { get; set; } = [];

    /// <summary>Notificaciones de la casilla; las pruebas de subsanación comparten la lista del repositorio de gestión (T406).</summary>
    public List<NotificacionDeCasilla> Notificaciones { get; set; } = [];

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

    /// <summary>Adjuntos de los expedientes (T441); antes no se descargaba nada en estas pruebas.</summary>
    public List<Adjunto> Adjuntos { get; } = [];

    /// <summary>El documento de respuesta notificado de cada expediente (T441).</summary>
    public Dictionary<Guid, Guid> DocumentosNotificados { get; } = [];

    public Task<Adjunto?> AdjuntoAsync(Guid expedienteId, Guid adjuntoId, CancellationToken cancelacion)
        => Task.FromResult(Adjuntos.SingleOrDefault(a => a.ExpedienteId == expedienteId && a.Id == adjuntoId));

    public Task<Guid?> DocumentoNotificadoAsync(Guid expedienteId, CancellationToken cancelacion)
        => Task.FromResult(DocumentosNotificados.TryGetValue(expedienteId, out var adjunto) ? (Guid?)adjunto : null);

    /// <summary>El entregable de la respuesta notificada de cada expediente (T497).</summary>
    public Dictionary<Guid, EntregableDeRespuesta> Entregables { get; } = [];

    public Task<EntregableDeRespuesta?> EntregableNotificadoAsync(Guid expedienteId, CancellationToken cancelacion)
        => Task.FromResult(Entregables.TryGetValue(expedienteId, out var entregable) ? entregable : null);

    /// <summary>Observaciones visibles; las pruebas de subsanación comparten la lista del repositorio de gestión (T288).</summary>
    public List<Observacion> Observaciones { get; set; } = [];

    public Task<Observacion?> ObservacionPendienteAsync(Guid expedienteId, CancellationToken cancelacion)
        => Task.FromResult(Observaciones.LastOrDefault(o => o.ExpedienteId == expedienteId && o.Estado == EstadoDeObservacion.Pendiente));

    public Task<DateTimeOffset?> SurteEfectoDeLaObservacionAsync(Guid observacionId, CancellationToken cancelacion)
        => Task.FromResult(Notificaciones.FirstOrDefault(n => n.ObservacionId == observacionId)?.SurteEfectoEn);

    public Task<IReadOnlyDictionary<Guid, NotificacionDeCasilla>> NotificacionesAsync(IReadOnlyCollection<Guid> notificacionIds, CancellationToken cancelacion)
        => Task.FromResult<IReadOnlyDictionary<Guid, NotificacionDeCasilla>>(
            Notificaciones.Where(n => notificacionIds.Contains(n.Id)).ToDictionary(n => n.Id));

    public Task<string> NombreDeInstitucionAsync(CancellationToken cancelacion) => Task.FromResult("Colegio de Prueba");

    public Task GuardarCambiosAsync(CancellationToken cancelacion) => Task.CompletedTask;
}
