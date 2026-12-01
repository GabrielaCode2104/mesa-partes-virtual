using MesaPartes.Application.Mensajeria;

namespace MesaPartes.Application.Puertos;

/// <summary>Puerto de envío de SMS (R-08, FR-035). Mismas reglas que <see cref="IEnviadorDeCorreo"/>.</summary>
public interface IEnviadorDeSms
{
    Task EnviarAsync(MensajeDeSms mensaje, CancellationToken cancelacion);
}
