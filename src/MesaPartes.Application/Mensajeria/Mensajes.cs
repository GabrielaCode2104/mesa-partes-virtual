namespace MesaPartes.Application.Mensajeria;

/// <summary>Canal por el que se envía un mensaje (R-08).</summary>
public enum CanalDeMensaje
{
    Correo,
    Sms,
}

/// <summary>Correo ya renderizado listo para enviar. El texto no lleva más datos personales que los necesarios (FR-035).</summary>
public sealed record MensajeDeCorreo(string Destinatario, string Asunto, string Texto);

/// <summary>SMS ya renderizado listo para enviar.</summary>
public sealed record MensajeDeSms(string Destinatario, string Texto);

/// <summary>Mensaje que un adaptador falso guardó en lugar de enviarlo (solo desarrollo y pruebas, R-08).</summary>
public sealed record MensajeCapturado(
    CanalDeMensaje Canal, string Destinatario, string? Asunto, string Texto, DateTimeOffset RecibidoEn);
