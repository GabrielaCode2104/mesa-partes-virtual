using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;

namespace MesaPartes.Infrastructure.Mensajeria.Twilio;

/// <summary>
/// Credenciales de Twilio (R-228): la cuenta (<c>AC…</c>), una clave de API (<c>SK…</c>) con su secreto, y el remitente: el
/// <i>Messaging Service</i> (<c>MG…</c>) o, como alternativa, un número de Twilio en E.164 (T460, R-229), porque la cuenta de
/// prueba no permite crear servicios. Al arrancar ya se validaron los prefijos, el formato del número y que haya exactamente uno.
/// </summary>
public sealed record OpcionesDeTwilio(
    string CuentaSid, string ClaveDeApiSid, string SecretoDeApi, string? ServicioDeMensajeriaSid, string? NumeroRemitente = null)
{
    /// <summary>Sin el secreto ni los identificadores: un registro nunca los muestra aunque alguien escriba las opciones.</summary>
    public override string ToString() => "OpcionesDeTwilio { }";
}

/// <summary>
/// Adaptador real de SMS con la API de mensajes de Twilio (T102; enmienda 25, P157, R-228; FR-013, FR-035). Hace
/// <c>POST /2010-04-01/Accounts/{CuentaSid}/Messages.json</c> con autenticación básica (SID de la clave de API y su secreto) y un
/// formulario con <c>To</c> en E.164 de Perú, el remitente (<c>MessagingServiceSid</c> o <c>From</c>, T460) y <c>Body</c>. Un solo
/// intento: si Twilio no acepta el
/// mensaje, lanza <see cref="EnvioNoAceptadoException"/> y el reintento es el de la bandeja de salida (R-08).
/// </summary>
public sealed partial class EnviadorDeSmsTwilio(HttpClient http, OpcionesDeTwilio opciones) : IEnviadorDeSms
{
    /// <summary>Nombre del cliente HTTP con su propia política de resiliencia.</summary>
    public const string NombreDelCliente = "Twilio";

    /// <summary>Dirección de la API REST de Twilio.</summary>
    public const string DireccionBase = "https://api.twilio.com/";

    /// <summary>
    /// El celular en E.164 de Perú: <c>+51</c> seguido de los 9 dígitos que empiezan con 9 (<c>ReglasDeRegistro.CelularValido</c>).
    /// Acepta también un valor que ya venga como <c>+519XXXXXXXX</c>. Cualquier otro valor es un fallo del envío, sin mostrarlo.
    /// </summary>
    public static string NumeroE164(string celular)
    {
        if (celular is not null && CelularPeruano().IsMatch(celular))
        {
            return "+51" + celular;
        }

        if (celular is not null && CelularPeruanoE164().IsMatch(celular))
        {
            return celular;
        }

        throw new EnvioNoAceptadoException("El celular no es un número peruano de 9 dígitos que empiece con 9; Twilio no lo recibió.");
    }

    public async Task EnviarAsync(MensajeDeSms mensaje, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        var destino = NumeroE164(mensaje.Destinatario);
        using var peticion = new HttpRequestMessage(
            HttpMethod.Post, $"2010-04-01/Accounts/{Uri.EscapeDataString(opciones.CuentaSid)}/Messages.json")
        {
            Content = new FormUrlEncodedContent(
            [
                new("To", destino),
                Remitente(),
                new("Body", mensaje.Texto),
            ]),
        };
        var basica = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{opciones.ClaveDeApiSid}:{opciones.SecretoDeApi}"));
        peticion.Headers.Authorization = new AuthenticationHeaderValue("Basic", basica);
        await EnvioHttp.EnviarAsync(http, peticion, "Twilio", cancelacion);
    }

    /// <summary>El número remitente (<c>From</c>) si está configurado; si no, el <i>Messaging Service</i>. Nunca los dos (R-229).</summary>
    private KeyValuePair<string, string> Remitente()
        => opciones.NumeroRemitente is { } numero
            ? new("From", numero)
            : new("MessagingServiceSid", opciones.ServicioDeMensajeriaSid
                ?? throw new EnvioNoAceptadoException("Twilio no tiene remitente configurado; no se llamó a Twilio."));

    [GeneratedRegex("^9[0-9]{8}$", RegexOptions.CultureInvariant)]
    private static partial Regex CelularPeruano();

    [GeneratedRegex(@"^\+519[0-9]{8}$", RegexOptions.CultureInvariant)]
    private static partial Regex CelularPeruanoE164();
}
