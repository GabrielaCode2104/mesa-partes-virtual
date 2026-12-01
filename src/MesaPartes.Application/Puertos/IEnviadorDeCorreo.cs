using MesaPartes.Application.Mensajeria;

namespace MesaPartes.Application.Puertos;

/// <summary>
/// Puerto de envío de correo (R-08, FR-035). Lo invoca solo el trabajo de la bandeja de salida; los casos de uso nunca
/// envían directamente. Un fallo debe lanzar una excepción para que el trabajo reintente.
/// </summary>
public interface IEnviadorDeCorreo
{
    Task EnviarAsync(MensajeDeCorreo mensaje, CancellationToken cancelacion);
}
