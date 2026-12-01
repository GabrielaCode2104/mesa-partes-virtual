namespace MesaPartes.Application.Autenticacion;

/// <summary>
/// Mensajes de las respuestas de acceso (T111, RNF-16): dicen qué ocurrió y qué hacer, sin códigos técnicos ni datos de la
/// cuenta. El código de error (<c>codigo</c>) es el que usan las pantallas; el mensaje es el texto de respaldo.
/// </summary>
public static class MensajesDeAcceso
{
    /// <summary>Cuenta bloqueada por intentos fallidos (FR-020): indica cuánto dura y cómo recuperar el acceso sin esperar.</summary>
    public static string CuentaBloqueada(TimeSpan duracion)
    {
        var minutos = Math.Max(1, (int)Math.Ceiling(duracion.TotalMinutes));
        var unidad = minutos == 1 ? "minuto" : "minutos";
        return $"La cuenta está bloqueada por {minutos} {unidad} por demasiados intentos fallidos. " +
               "Espere ese tiempo o use «¿Olvidó su contraseña?» para crear una contraseña nueva.";
    }
}
