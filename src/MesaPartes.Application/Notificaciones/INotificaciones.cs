using MesaPartes.Application.Presentacion;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Notificaciones;

namespace MesaPartes.Application.Notificaciones;

/// <summary>
/// Notificación de la casilla tal como la ve su titular (esquema <c>Notificacion</c>; enmiendas 20 y 23, FR-294, FR-305, FR-306).
/// La de la respuesta trae el resultado, el motivo solo si se denegó, el documento firmado, el plazo para confirmar y los días
/// hábiles que quedan. El estado de cada aviso es nulo si la notificación no tiene ese mensaje.
/// </summary>
public sealed record NotificacionVista(
    Guid Id, string Tipo, string Titulo, string NumeroExpediente, Guid ExpedienteId, Guid? ConstanciaId, DateTimeOffset DepositadaEn,
    DateTimeOffset SurteEfectoEn, DateTimeOffset? PrimeraLecturaEn, DateTimeOffset? PlazoConfirmacionHasta,
    string? Resultado = null, string? MotivoDenegacion = null, AdjuntoVista? Adjunto = null, int? DiasHabilesRestantes = null,
    string? AvisoCorreo = null, string? AvisoSms = null, string TramiteNombre = "", string? DocumentoNombre = null);

/// <summary>Una página de notificaciones del titular y cuántas tiene sin leer en total (<c>listarNotificaciones</c>).</summary>
public sealed record NotificacionesDeLaCasilla(IReadOnlyList<NotificacionVista> Notificaciones, int SinLeer);

/// <summary>La decisión firmada que acompaña a la notificación de la respuesta: el resultado, el motivo descifrado y el documento.</summary>
public sealed record RespuestaEnCasilla(string Resultado, string? Motivo, Adjunto Documento);

/// <summary>
/// Una notificación con el número visible de su expediente, su constancia de notificación si tiene una, la respuesta firmada si es
/// de tipo <c>respuesta</c> y el estado de los mensajes de sus avisos (enmienda 23).
/// </summary>
public sealed record NotificacionEnCasilla(
    NotificacionDeCasilla Notificacion, string NumeroExpediente, Guid? ConstanciaId, RespuestaEnCasilla? Respuesta = null,
    EstadoDeMensaje? Correo = null, EstadoDeMensaje? Sms = null, string TramiteNombre = "");

/// <summary>
/// Casos de uso del titular sobre las notificaciones de su casilla (FR-249, FR-294, PA-12). La notificación de otro titular o de
/// otra institución es <c>no_encontrado</c>, igual que una inexistente.
/// </summary>
public interface INotificaciones
{
    /// <summary>Las notificaciones del titular, de la más reciente a la más antigua, de 20 en 20; con <paramref name="tipo"/>, solo ese tipo.</summary>
    Task<NotificacionesDeLaCasilla> ListarAsync(Guid titularId, string? tipo, int pagina, CancellationToken cancelacion);

    /// <summary>Abre la notificación: registra la primera lectura una sola vez (acuse automático, PA-12) y la audita.</summary>
    Task<Resultado<NotificacionVista>> AbrirAsync(Guid titularId, Guid notificacionId, CancellationToken cancelacion);
}

/// <summary>Puerto de las notificaciones de la casilla del titular en la institución activa (filtro global y RLS).</summary>
public interface IRepositorioDeNotificaciones
{
    /// <summary>Una página de las notificaciones de la casilla del titular, de la más reciente a la más antigua.</summary>
    Task<IReadOnlyList<NotificacionEnCasilla>> DelTitularAsync(Guid titularId, string? tipo, int saltar, int tomar, CancellationToken cancelacion);

    /// <summary>Cuántas notificaciones de la casilla del titular no tienen primera lectura.</summary>
    Task<int> SinLeerAsync(Guid titularId, CancellationToken cancelacion);

    /// <summary>La notificación de la casilla del titular, con seguimiento de cambios; nula si no existe o es de otra casilla.</summary>
    Task<NotificacionEnCasilla?> DelTitularAsync(Guid titularId, Guid notificacionId, CancellationToken cancelacion);

    /// <summary>Guarda la lectura y los eventos de auditoría de la unidad de trabajo.</summary>
    Task GuardarCambiosAsync(CancellationToken cancelacion);
}
