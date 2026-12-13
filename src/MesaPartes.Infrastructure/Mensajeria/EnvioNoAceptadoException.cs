using System.Globalization;

namespace MesaPartes.Infrastructure.Mensajeria;

/// <summary>
/// El proveedor de correo o de SMS no aceptó el mensaje (T102, R-228). El mensaje nombra solo el proveedor y el código de estado
/// HTTP o el tipo de error: nunca la clave, el destinatario, el texto ni el cuerpo de la respuesta (FR-035). El trabajo de la
/// bandeja de salida la trata como cualquier fallo: cuenta el intento y reintenta con su retroceso (R-08).
/// </summary>
public sealed class EnvioNoAceptadoException : Exception
{
    public EnvioNoAceptadoException()
    {
    }

    public EnvioNoAceptadoException(string message)
        : base(message)
    {
    }

    public EnvioNoAceptadoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Envío HTTP común a los adaptadores reales: un solo intento y todo fallo como <see cref="EnvioNoAceptadoException"/>.</summary>
internal static class EnvioHttp
{
    /// <summary>
    /// Envía la solicitud y exige una respuesta de éxito. No lee el cuerpo de la respuesta, que puede repetir el destinatario. Una
    /// excepción de red o un tiempo agotado se convierten en <see cref="EnvioNoAceptadoException"/> <b>sin</b> la excepción interna
    /// (su mensaje podría llevar datos): así el trabajo de envío cuenta el intento en lugar de tratarlo como una cancelación. Solo
    /// la cancelación del llamador se propaga tal cual.
    /// </summary>
    public static async Task EnviarAsync(HttpClient http, HttpRequestMessage peticion, string proveedor, CancellationToken cancelacion)
    {
        HttpResponseMessage respuesta;
        try
        {
            respuesta = await http.SendAsync(peticion, HttpCompletionOption.ResponseHeadersRead, cancelacion);
        }
        catch (Exception ex) when (!cancelacion.IsCancellationRequested)
        {
            throw new EnvioNoAceptadoException($"{proveedor} no respondió al envío ({ex.GetType().Name}).");
        }

        using (respuesta)
        {
            if (!respuesta.IsSuccessStatusCode)
            {
                throw new EnvioNoAceptadoException(string.Format(
                    CultureInfo.InvariantCulture, "{0} no aceptó el envío (HTTP {1}).", proveedor, (int)respuesta.StatusCode));
            }
        }
    }
}
