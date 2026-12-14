namespace MesaPartes.Application.Mensajeria;

/// <summary>
/// Estado del canal SMS para los casos de uso (enmienda 30, P164, R-232). Lo lee una sola vez la composición de
/// <c>Mensajeria:CanalSms</c> (<c>Encendido</c> o <c>Apagado</c>, apagado por defecto), para que Application no lea la
/// configuración. Con el canal apagado no se encola ningún SMS y los avisos salen solo por correo.
/// </summary>
public sealed record OpcionesDeMensajeria(bool SmsEncendido)
{
    /// <summary>El valor por defecto: sin SMS.</summary>
    public static OpcionesDeMensajeria Apagado { get; } = new(false);

    public static OpcionesDeMensajeria Encendido { get; } = new(true);
}
