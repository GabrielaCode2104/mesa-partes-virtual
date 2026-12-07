using MesaPartes.Application.Auditoria;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Notificaciones;

/// <summary>
/// Casos de uso del titular sobre las notificaciones de su casilla (T406, enmienda 20, FR-249, FR-294, PA-12). La lista va de 20
/// en 20 con cuántas hay sin leer. Abrir una notificación es el acuse de recibo automático: la primera lectura se guarda y se audita
/// una sola vez, y las siguientes aperturas no la cambian ni se auditan.
/// </summary>
public sealed class ServicioDeNotificaciones(
    IRepositorioDeNotificaciones repositorio,
    IRegistroDeAuditoria auditoria,
    IReloj reloj,
    Puertos.ICalendarioInstitucional calendario) : INotificaciones
{
    /// <summary>Tamaño de página de la lista, igual que «Mis expedientes».</summary>
    public const int TamanoDePagina = 20;

    private static readonly ErrorDeDominio NoExiste = ErrorDeDominio.NoEncontrado("no_encontrado", "La notificación no existe.");

    /// <summary>Calendario de la institución para los días hábiles que quedan para confirmar (esqueleto de T441).</summary>
    private Puertos.ICalendarioInstitucional Calendario { get; } = calendario;

    public async Task<NotificacionesDeLaCasilla> ListarAsync(Guid titularId, string? tipo, int pagina, CancellationToken cancelacion)
    {
        var saltar = (Math.Max(pagina, 1) - 1) * TamanoDePagina;
        var notificaciones = await repositorio.DelTitularAsync(titularId, tipo, saltar, TamanoDePagina, cancelacion);
        var sinLeer = await repositorio.SinLeerAsync(titularId, cancelacion);
        return new NotificacionesDeLaCasilla([.. notificaciones.Select(Vista)], sinLeer);
    }

    public async Task<Resultado<NotificacionVista>> AbrirAsync(Guid titularId, Guid notificacionId, CancellationToken cancelacion)
    {
        var encontrada = await repositorio.DelTitularAsync(titularId, notificacionId, cancelacion);
        if (encontrada is null)
        {
            return Resultado.Fallo<NotificacionVista>(NoExiste);
        }

        if (encontrada.Notificacion.RegistrarLectura(reloj.AhoraUtc))
        {
            auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.NotificacionLeida, ResultadoDeAuditoria.Exito)
            {
                ActorUsuarioId = titularId,
                ActorRol = Roles.Administrado,
                EntidadTipo = "notificacion",
                EntidadId = encontrada.Notificacion.Id,
            });
            await repositorio.GuardarCambiosAsync(cancelacion);
        }

        return Resultado.Exito(Vista(encontrada));
    }

    private static NotificacionVista Vista(NotificacionEnCasilla encontrada)
    {
        var n = encontrada.Notificacion;
        return new NotificacionVista(
            n.Id, n.Tipo, n.Titulo, encontrada.NumeroExpediente, n.ExpedienteId, encontrada.ConstanciaId, n.DepositadaEn, n.SurteEfectoEn,
            n.PrimeraLecturaEn, n.PlazoConfirmacionHasta);
    }
}
