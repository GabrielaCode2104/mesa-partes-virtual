using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;

namespace MesaPartes.Infrastructure.Mensajeria.Resend;

/// <summary>Clave de API y remitente de Resend (R-228). El remitente ya se validó en el dominio de la plataforma al arrancar.</summary>
public sealed record OpcionesDeResend(string ClaveDeApi, string Remitente)
{
    /// <summary>Sin la clave: un registro nunca la muestra aunque alguien escriba las opciones.</summary>
    public override string ToString() => $"OpcionesDeResend {{ Remitente = {Remitente} }}";
}

/// <summary>
/// Adaptador real de correo con la API de Resend (T102; enmienda 25, P157, R-228; FR-009, FR-035). Hace
/// <c>POST /emails</c> con la clave en <c>Authorization: Bearer</c> y un JSON con <c>from</c>, <c>to</c>, <c>subject</c> y
/// <c>text</c>. Un solo intento: si Resend no acepta el correo, lanza <see cref="EnvioNoAceptadoException"/> y el reintento es el
/// de la bandeja de salida (R-08).
/// </summary>
public sealed class EnviadorDeCorreoResend(HttpClient http, OpcionesDeResend opciones) : IEnviadorDeCorreo
{
    /// <summary>Nombre del cliente HTTP con su propia política de resiliencia.</summary>
    public const string NombreDelCliente = "Resend";

    /// <summary>Dirección de la API de Resend.</summary>
    public const string DireccionBase = "https://api.resend.com/";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task EnviarAsync(MensajeDeCorreo mensaje, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        using var peticion = new HttpRequestMessage(HttpMethod.Post, "emails")
        {
            Content = JsonContent.Create(
                new CuerpoDeCorreo(opciones.Remitente, [mensaje.Destinatario], mensaje.Asunto, mensaje.Texto), options: Json),
        };
        peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", opciones.ClaveDeApi);
        await EnvioHttp.EnviarAsync(http, peticion, "Resend", cancelacion);
    }

    private sealed record CuerpoDeCorreo(string From, string[] To, string Subject, string Text);
}
