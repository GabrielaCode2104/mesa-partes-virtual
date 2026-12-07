using MesaPartes.Application.Notificaciones;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Notificaciones;
using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Infrastructure.Persistencia.Expedientes;

/// <summary>
/// Notificaciones de la casilla del titular (T407; enmienda 20, FR-249, FR-294). Toda consulta pasa por el filtro global de la
/// institución activa y por RLS (principio II), y solo trae las de la casilla del titular: la de otro titular no existe para él.
/// Cada notificación viene con el número visible de su expediente y su constancia de notificación, si tiene una.
/// </summary>
public sealed class RepositorioDeNotificaciones(MesaPartesDbContext db) : IRepositorioDeNotificaciones
{
    public async Task<IReadOnlyList<NotificacionEnCasilla>> DelTitularAsync(
        Guid titularId, string? tipo, int saltar, int tomar, CancellationToken cancelacion)
    {
        var notificaciones = DeLaCasilla(titularId, db.Set<NotificacionDeCasilla>().AsNoTracking());
        if (tipo is not null)
        {
            notificaciones = notificaciones.Where(n => n.Tipo == tipo);
        }

        var pagina = notificaciones.OrderByDescending(n => n.DepositadaEn).ThenByDescending(n => n.Id).Skip(saltar).Take(tomar);
        return await ArmarAsync(pagina, cancelacion);
    }

    public Task<int> SinLeerAsync(Guid titularId, CancellationToken cancelacion)
        => DeLaCasilla(titularId, db.Set<NotificacionDeCasilla>().AsNoTracking()).CountAsync(n => n.PrimeraLecturaEn == null, cancelacion);

    public async Task<NotificacionEnCasilla?> DelTitularAsync(Guid titularId, Guid notificacionId, CancellationToken cancelacion)
    {
        // Con seguimiento de cambios: abrirla guarda la primera lectura. Se carga sola, sin proyección.
        var notificacion = await DeLaCasilla(titularId, db.Set<NotificacionDeCasilla>()).SingleOrDefaultAsync(n => n.Id == notificacionId, cancelacion);
        if (notificacion is null)
        {
            return null;
        }

        var datos = (await ArmarAsync(DeLaCasilla(titularId, db.Set<NotificacionDeCasilla>().AsNoTracking()).Where(n => n.Id == notificacionId), cancelacion))
            .Single();
        return datos with { Notificacion = notificacion };
    }

    public Task GuardarCambiosAsync(CancellationToken cancelacion) => db.SaveChangesAsync(cancelacion);

    private IQueryable<NotificacionDeCasilla> DeLaCasilla(Guid titularId, IQueryable<NotificacionDeCasilla> notificaciones)
    {
        // Sin AsNoTracking: EF lo aplicaría a toda la consulta, también a la notificación que se abre.
        var casillas = db.Set<Casilla>().Where(c => c.UsuarioId == titularId).Select(c => c.Id);
        return notificaciones.Where(n => casillas.Contains(n.CasillaId));
    }

    /// <summary>Agrega a cada notificación el número de su expediente y su constancia de notificación, conservando el orden.</summary>
    private async Task<List<NotificacionEnCasilla>> ArmarAsync(IQueryable<NotificacionDeCasilla> notificaciones, CancellationToken cancelacion)
    {
        var filas = await notificaciones
            .Select(n => new
            {
                Notificacion = n,
                Numero = db.Set<Expediente>().Where(e => e.Id == n.ExpedienteId).Select(e => new { e.Anio, e.Numero }).Single(),
                ConstanciaId = db.Set<Constancia>()
                    .Where(c => c.Tipo == TipoDeConstancia.Notificacion && c.ReferenciaId == n.Id)
                    .Select(c => (Guid?)c.Id)
                    .FirstOrDefault(),
            })
            .ToListAsync(cancelacion);
        return [.. filas.Select(f => new NotificacionEnCasilla(
            f.Notificacion, NumeroDeExpediente.Crear(f.Numero.Anio, f.Numero.Numero).ToString(), f.ConstanciaId))];
    }
}
