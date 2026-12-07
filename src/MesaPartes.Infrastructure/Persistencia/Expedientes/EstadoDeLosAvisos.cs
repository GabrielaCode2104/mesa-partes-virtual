using MesaPartes.Application.Notificaciones;
using MesaPartes.Infrastructure.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Infrastructure.Persistencia.Expedientes;

/// <summary>
/// Estado de los mensajes de la bandeja de salida que avisan de una notificación (T444; enmienda 23, FR-306). Se lee de cada mensaje
/// sin copias, por la institución activa (filtro global y RLS). Solo se proyectan el estado y los intentos: el destinatario y los
/// parámetros cifrados no se leen.
/// </summary>
internal static class EstadoDeLosAvisos
{
    public static async Task<IReadOnlyDictionary<Guid, EstadoDeMensaje>> LeerAsync(
        MesaPartesDbContext db, IEnumerable<Guid?> mensajeIds, CancellationToken cancelacion)
    {
        var ids = mensajeIds.OfType<Guid>().Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, EstadoDeMensaje>();
        }

        var mensajes = await db.Set<MensajeSaliente>().AsNoTracking()
            .Where(m => ids.Contains(m.Id))
            .Select(m => new { m.Id, m.Estado, m.Intentos })
            .ToListAsync(cancelacion);
        return mensajes.ToDictionary(m => m.Id, m => new EstadoDeMensaje(m.Estado, m.Intentos));
    }

    /// <summary>El estado del mensaje; nulo si la notificación no tiene ese aviso.</summary>
    public static EstadoDeMensaje? De(IReadOnlyDictionary<Guid, EstadoDeMensaje> estados, Guid? mensajeId)
        => mensajeId is { } id ? estados.GetValueOrDefault(id) : null;
}
