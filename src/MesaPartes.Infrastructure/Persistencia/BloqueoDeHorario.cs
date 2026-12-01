using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>
/// Bloqueo consultivo por institución que serializa, dentro de su transacción, dos operaciones que juntas romperían una regla
/// (FR-264, R-215): vaciar el horario de atención y activar un trámite. Quien lo toma espera a que la otra confirme o revierta, y
/// después lee el estado ya confirmado; así nunca queda un trámite activo en una institución sin horario. El bloqueo se libera solo
/// al terminar la transacción.
/// </summary>
public static class BloqueoDeHorario
{
    /// <summary>Toma el bloqueo de la institución en la transacción actual del contexto (debe haber una abierta).</summary>
    public static Task TomarAsync(DbContext db, Guid institucionId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(db);
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("El bloqueo del horario necesita una transacción abierta.");
        }

        return db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock(hashtextextended({0}, 0))", [$"horario:{institucionId:D}"], cancelacion);
    }
}
