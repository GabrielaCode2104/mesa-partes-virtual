using MesaPartes.Application.Notificaciones;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Firmas;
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

    /// <summary>
    /// Agrega a cada notificación el número de su expediente, su constancia de notificación, el estado de los mensajes de sus avisos
    /// (enmienda 23, FR-306) y, si es la respuesta, la decisión firmada con el motivo descifrado y el documento, conservando el orden.
    /// </summary>
    private async Task<List<NotificacionEnCasilla>> ArmarAsync(IQueryable<NotificacionDeCasilla> notificaciones, CancellationToken cancelacion)
    {
        var filas = await notificaciones
            .Select(n => new
            {
                Notificacion = n,
                Numero = db.Set<Expediente>().Where(e => e.Id == n.ExpedienteId)
                    .Select(e => new { e.Anio, e.Numero, e.TramiteCongelado }).Single(),
                ConstanciaId = db.Set<Constancia>()
                    .Where(c => c.Tipo == TipoDeConstancia.Notificacion && c.ReferenciaId == n.Id)
                    .Select(c => (Guid?)c.Id)
                    .FirstOrDefault(),
            })
            .ToListAsync(cancelacion);

        var estados = await EstadoDeLosAvisos.LeerAsync(
            db, filas.SelectMany(f => new[] { f.Notificacion.MensajeCorreoId, f.Notificacion.MensajeSmsId }), cancelacion);
        var respuestas = await RespuestasAsync([.. filas.Select(f => f.Notificacion)], cancelacion);
        return [.. filas.Select(f => new NotificacionEnCasilla(
            f.Notificacion, NumeroDeExpediente.Crear(f.Numero.Anio, f.Numero.Numero).ToString(), f.ConstanciaId,
            respuestas.GetValueOrDefault(f.Notificacion.Id),
            EstadoDeLosAvisos.De(estados, f.Notificacion.MensajeCorreoId), EstadoDeLosAvisos.De(estados, f.Notificacion.MensajeSmsId),
            f.Numero.TramiteCongelado.Nombre))];
    }

    /// <summary>
    /// La decisión firmada de cada notificación de respuesta: la última firma de su documento, con el motivo descifrado al
    /// materializarla, y el documento con su nombre descifrado.
    /// </summary>
    private async Task<Dictionary<Guid, RespuestaEnCasilla>> RespuestasAsync(
        IReadOnlyList<NotificacionDeCasilla> notificaciones, CancellationToken cancelacion)
    {
        var deRespuesta = notificaciones.Where(n => n.Tipo == TipoDeNotificacion.Respuesta && n.AdjuntoId is not null).ToList();
        if (deRespuesta.Count == 0)
        {
            return [];
        }

        var documentoIds = deRespuesta.Select(n => n.AdjuntoId!.Value).Distinct().ToList();
        var documentos = await db.Set<Adjunto>().AsNoTracking().Where(a => documentoIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, cancelacion);
        var firmas = (await db.Set<Firma>().AsNoTracking().Where(f => documentoIds.Contains(f.AdjuntoId)).ToListAsync(cancelacion))
            .GroupBy(f => f.AdjuntoId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(f => f.FirmadoEn).ThenByDescending(f => f.Id).First());

        var respuestas = new Dictionary<Guid, RespuestaEnCasilla>();
        foreach (var notificacion in deRespuesta)
        {
            var documentoId = notificacion.AdjuntoId!.Value;
            if (firmas.TryGetValue(documentoId, out var firma) && documentos.TryGetValue(documentoId, out var documento))
            {
                respuestas[notificacion.Id] = new RespuestaEnCasilla(firma.Resultado, firma.Motivo, documento);
            }
        }

        return respuestas;
    }
}
