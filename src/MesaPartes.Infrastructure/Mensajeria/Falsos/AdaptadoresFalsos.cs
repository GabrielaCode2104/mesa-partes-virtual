using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;

namespace MesaPartes.Infrastructure.Mensajeria.Falsos;

/// <summary>
/// Buzón en memoria de los adaptadores falsos (T053, R-08). Es un singleton por proceso: lo comparten los adaptadores,
/// el servidor de trabajos y el endpoint de desarrollo. Una tabla de desarrollo no es necesaria mientras la API y los
/// trabajos corran en el mismo proceso.
/// </summary>
public sealed class BuzonDeMensajesFalsos : IBuzonDeDesarrollo
{
    private readonly List<MensajeCapturado> _mensajes = [];
    private readonly Lock _candado = new();

    public IReadOnlyList<MensajeCapturado> Mensajes
    {
        get
        {
            lock (_candado)
            {
                return [.. _mensajes];
            }
        }
    }

    public void Agregar(MensajeCapturado mensaje)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        lock (_candado)
        {
            _mensajes.Add(mensaje);
        }
    }

    public void Limpiar()
    {
        lock (_candado)
        {
            _mensajes.Clear();
        }
    }
}

/// <summary>Adaptador falso de correo: guarda el mensaje en el buzón y no envía nada.</summary>
public sealed class EnviadorDeCorreoFalso(BuzonDeMensajesFalsos buzon, IReloj reloj) : IEnviadorDeCorreo
{
    public Task EnviarAsync(MensajeDeCorreo mensaje, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        buzon.Agregar(new MensajeCapturado(CanalDeMensaje.Correo, mensaje.Destinatario, mensaje.Asunto, mensaje.Texto, reloj.AhoraUtc));
        return Task.CompletedTask;
    }
}

/// <summary>Adaptador falso de SMS: guarda el mensaje en el buzón y no envía nada.</summary>
public sealed class EnviadorDeSmsFalso(BuzonDeMensajesFalsos buzon, IReloj reloj) : IEnviadorDeSms
{
    public Task EnviarAsync(MensajeDeSms mensaje, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        buzon.Agregar(new MensajeCapturado(CanalDeMensaje.Sms, mensaje.Destinatario, null, mensaje.Texto, reloj.AhoraUtc));
        return Task.CompletedTask;
    }
}
