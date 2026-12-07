using MesaPartes.Application.Expedientes;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Notificaciones;
using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Infrastructure.Persistencia.Expedientes;

/// <summary>
/// Contadores de la casilla del titular (T254): expedientes, constancias y notificaciones suyos, con el filtro global de la
/// institución activa y RLS. Las notificaciones son todas las de su casilla, leídas o no (T407, enmienda 20).
/// </summary>
public sealed class ContadoresDeCasillaConsulta(MesaPartesDbContext db) : IContadoresDeCasilla
{
    public async Task<ContadoresDeCasilla> DelTitularAsync(Guid usuarioId, CancellationToken cancelacion)
    {
        var expedientes = db.Set<Expediente>().AsNoTracking().Where(e => e.SolicitanteId == usuarioId);
        var solicitudes = await expedientes.CountAsync(cancelacion);
        var documentos = solicitudes == 0
            ? 0
            : await db.Set<Constancia>().AsNoTracking().CountAsync(c => expedientes.Any(e => e.Id == c.ExpedienteId), cancelacion);
        var casillas = db.Set<Casilla>().AsNoTracking().Where(c => c.UsuarioId == usuarioId).Select(c => c.Id);
        var notificaciones = await db.Set<NotificacionDeCasilla>().AsNoTracking().CountAsync(n => casillas.Contains(n.CasillaId), cancelacion);
        return new ContadoresDeCasilla(notificaciones, solicitudes, documentos);
    }
}
