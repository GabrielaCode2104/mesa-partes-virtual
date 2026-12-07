using MesaPartes.Domain.Notificaciones;

namespace MesaPartes.Application.Notificaciones;

/// <summary>Estado de un mensaje de la bandeja de salida y cuántos intentos de envío lleva (data-model.md <c>mensajes_salientes</c>).</summary>
public sealed record EstadoDeMensaje(string Estado, int Intentos);

/// <summary>
/// Estado de un aviso por correo o SMS de una notificación, leído de su mensaje de la bandeja de salida sin copias (enmienda 23,
/// FR-306): <c>enviado</c> si el mensaje se envió, <c>fallido</c> si tiene al menos un intento fallido o quedó fallido, y
/// <c>pendiente</c> en otro caso.
/// </summary>
public static class AvisosDeNotificacion
{
    /// <summary>El estado del aviso; nulo si la notificación no tiene ese mensaje (por ejemplo, el SMS sin celular).</summary>
    public static string? Estado(EstadoDeMensaje? mensaje)
    {
        if (mensaje is null)
        {
            return null;
        }

        if (mensaje.Estado == EstadoDeAviso.Enviado)
        {
            return EstadoDeAviso.Enviado;
        }

        // Un intento que no terminó en «enviado» falló: el envío exitoso cambia el estado en el mismo intento.
        return mensaje.Estado == EstadoDeAviso.Fallido || mensaje.Intentos > 0 ? EstadoDeAviso.Fallido : EstadoDeAviso.Pendiente;
    }
}
