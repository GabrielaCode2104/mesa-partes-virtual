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

    /// <summary>Estado HTTP con el que el proveedor rechazó el envío; nulo si no hubo respuesta (red, tiempo agotado) o el envío ni salió.</summary>
    public int? EstadoHttp { get; init; }

    /// <summary>
    /// Código numérico de error del proveedor (por ejemplo el <c>code</c> de Twilio, enmienda 29), si su respuesta lo trae como un
    /// entero válido. Es lo único que se toma del cuerpo de la respuesta: nunca su texto, que puede repetir el destinatario.
    /// </summary>
    public int? CodigoDelProveedor { get; init; }
}

/// <summary>Envío HTTP común a los adaptadores reales: un solo intento y todo fallo como <see cref="EnvioNoAceptadoException"/>.</summary>
internal static class EnvioHttp
{
    /// <summary>
    /// Envía la solicitud y exige una respuesta de éxito. No lee el cuerpo de la respuesta, que puede repetir el destinatario. Una
    /// excepción de red o un tiempo agotado se convierten en <see cref="EnvioNoAceptadoException"/> <b>sin</b> la excepción interna
    /// (su mensaje podría llevar datos): así el trabajo de envío cuenta el intento en lugar de tratarlo como una cancelación. Solo
    /// la cancelación del llamador se propaga tal cual. Si <paramref name="leerCodigoDeError"/> existe, se llama solo ante un rechazo
    /// para extraer del cuerpo un código numérico (nada más); si falla, el envío falla igual, sin código.
    /// </summary>
    public static async Task EnviarAsync(
        HttpClient http,
        HttpRequestMessage peticion,
        string proveedor,
        CancellationToken cancelacion,
        Func<HttpResponseMessage, CancellationToken, Task<int?>>? leerCodigoDeError = null)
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
                var estado = (int)respuesta.StatusCode;
                var codigo = await LeerCodigoAsync(respuesta, leerCodigoDeError, cancelacion);
                var detalle = codigo is null
                    ? string.Format(CultureInfo.InvariantCulture, "HTTP {0}", estado)
                    : string.Format(CultureInfo.InvariantCulture, "HTTP {0}, código de error {1}", estado, codigo);
                throw new EnvioNoAceptadoException($"{proveedor} no aceptó el envío ({detalle}).")
                {
                    EstadoHttp = estado,
                    CodigoDelProveedor = codigo,
                };
            }
        }
    }

    private static async Task<int?> LeerCodigoAsync(
        HttpResponseMessage respuesta, Func<HttpResponseMessage, CancellationToken, Task<int?>>? leerCodigoDeError, CancellationToken cancelacion)
    {
        if (leerCodigoDeError is null)
        {
            return null;
        }

        try
        {
            return await leerCodigoDeError(respuesta, cancelacion);
        }
        catch (Exception) when (!cancelacion.IsCancellationRequested)
        {
            // El código es un dato de diagnóstico: si no se puede leer, el envío falla igual y sin él.
            return null;
        }
    }
}
