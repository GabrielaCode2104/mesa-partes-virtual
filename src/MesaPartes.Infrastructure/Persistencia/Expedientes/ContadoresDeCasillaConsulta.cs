using MesaPartes.Application.Expedientes;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Expedientes;
using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Infrastructure.Persistencia.Expedientes;

/// <summary>
/// Contadores de la casilla del titular (T254): expedientes y constancias suyos, con el filtro global de la institución activa y
/// RLS. Las notificaciones quedan en cero hasta que exista <c>notificaciones_casilla</c> (corte 5, R-212).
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
        return new ContadoresDeCasilla(Notificaciones: 0, solicitudes, documentos);
    }
}
