using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Presentacion;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Firmas;
using MesaPartes.Domain.Plazos;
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

    public async Task<NotificacionesDeLaCasilla> ListarAsync(Guid titularId, string? tipo, int pagina, CancellationToken cancelacion)
    {
        var saltar = (Math.Max(pagina, 1) - 1) * TamanoDePagina;
        var notificaciones = await repositorio.DelTitularAsync(titularId, tipo, saltar, TamanoDePagina, cancelacion);
        var sinLeer = await repositorio.SinLeerAsync(titularId, cancelacion);
        var vistas = new List<NotificacionVista>(notificaciones.Count);
        foreach (var notificacion in notificaciones)
        {
            vistas.Add(await VistaAsync(notificacion, cancelacion));
        }

        return new NotificacionesDeLaCasilla(vistas, sinLeer);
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

        return Resultado.Exito(await VistaAsync(encontrada, cancelacion));
    }

    /// <summary>
    /// La notificación como la ve el titular. La de la respuesta (enmienda 23, FR-251, FR-305) trae la decisión, el motivo solo si
    /// se denegó, el documento firmado y los días hábiles que quedan para confirmar con el calendario de la institución; el estado de
    /// cada aviso se lee de su mensaje (FR-306).
    /// </summary>
    private async Task<NotificacionVista> VistaAsync(NotificacionEnCasilla encontrada, CancellationToken cancelacion)
    {
        var n = encontrada.Notificacion;
        var respuesta = encontrada.Respuesta;
        int? diasRestantes = null;
        if (n.PlazoConfirmacionHasta is { } plazo)
        {
            var calendarioDeLaInstitucion = await calendario.ObtenerAsync(cancelacion);
            diasRestantes = CalculadoraDePlazos.DiasHabilesRestantes(
                reloj.AhoraUtc, plazo, calendarioDeLaInstitucion.Horario, calendarioDeLaInstitucion.DiasInhabiles);
        }

        return new NotificacionVista(
            n.Id, n.Tipo, n.Titulo, encontrada.NumeroExpediente, n.ExpedienteId, encontrada.ConstanciaId, n.DepositadaEn, n.SurteEfectoEn,
            n.PrimeraLecturaEn, n.PlazoConfirmacionHasta,
            Resultado: respuesta?.Resultado,
            MotivoDenegacion: respuesta?.Resultado == ResultadoDeFirma.Denegado ? respuesta.Motivo : null,
            Adjunto: respuesta is null ? null : DelDocumento(respuesta.Documento),
            DiasHabilesRestantes: diasRestantes,
            AvisoCorreo: AvisosDeNotificacion.Estado(encontrada.Correo),
            AvisoSms: AvisosDeNotificacion.Estado(encontrada.Sms),
            TramiteNombre: encontrada.TramiteNombre,
            DocumentoNombre: respuesta?.Documento.NombreOriginalEnClaro);
    }

    private static AdjuntoVista DelDocumento(Adjunto documento)
        => new(documento.Id, documento.Rol, documento.RequisitoId, documento.NombreOriginalEnClaro ?? "documento", documento.TipoContenido,
            documento.TamanoBytes, documento.Sha256, documento.SubidoEn);
}
