using MesaPartes.Application.Notificaciones;

namespace MesaPartes.Application.Tests.Notificaciones;

/// <summary>
/// Repositorio de notificaciones en memoria (T406). Cada notificación pertenece a la casilla de un titular; como Infrastructure,
/// lista de la más reciente a la más antigua y la notificación de otro titular no existe para quien consulta.
/// </summary>
internal sealed class RepositorioDeNotificacionesFalso : IRepositorioDeNotificaciones
{
    public List<(Guid Titular, NotificacionEnCasilla Notificacion)> Notificaciones { get; } = [];

    public int Guardados { get; private set; }

    public (string? Tipo, int Saltar, int Tomar)? UltimaConsulta { get; private set; }

    public Task<IReadOnlyList<NotificacionEnCasilla>> DelTitularAsync(Guid titularId, string? tipo, int saltar, int tomar, CancellationToken cancelacion)
    {
        UltimaConsulta = (tipo, saltar, tomar);
        return Task.FromResult<IReadOnlyList<NotificacionEnCasilla>>([.. Notificaciones
            .Where(n => n.Titular == titularId && (tipo is null || n.Notificacion.Notificacion.Tipo == tipo))
            .Select(n => n.Notificacion)
            .OrderByDescending(n => n.Notificacion.DepositadaEn).ThenByDescending(n => n.Notificacion.Id)
            .Skip(saltar).Take(tomar)]);
    }

    public Task<int> SinLeerAsync(Guid titularId, CancellationToken cancelacion)
        => Task.FromResult(Notificaciones.Count(n => n.Titular == titularId && n.Notificacion.Notificacion.PrimeraLecturaEn is null));

    public Task<NotificacionEnCasilla?> DelTitularAsync(Guid titularId, Guid notificacionId, CancellationToken cancelacion)
        => Task.FromResult(Notificaciones
            .Where(n => n.Titular == titularId && n.Notificacion.Notificacion.Id == notificacionId)
            .Select(n => n.Notificacion)
            .SingleOrDefault());

    public Task GuardarCambiosAsync(CancellationToken cancelacion)
    {
        Guardados++;
        return Task.CompletedTask;
    }
}
