using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;

namespace MesaPartes.Infrastructure.Mensajeria;

/// <summary>
/// Enviador de SMS con el canal apagado (enmienda 30, P164, R-232). No llama a ningún proveedor: rechaza el envío con
/// <see cref="EnvioNoAceptadoException"/>, sin el destinatario ni el texto (FR-035). Con el canal apagado los casos de uso no
/// encolan SMS; esto solo alcanza a un SMS que ya estaba pendiente al apagar el canal, que la bandeja de salida deja fallido con sus
/// reintentos de siempre (R-08).
/// </summary>
public sealed class EnviadorDeSmsApagado : IEnviadorDeSms
{
    public Task EnviarAsync(MensajeDeSms mensaje, CancellationToken cancelacion)
        => throw new EnvioNoAceptadoException("El canal SMS está apagado (Mensajeria:CanalSms). El SMS no se envía.");
}
