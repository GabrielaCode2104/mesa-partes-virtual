using System.Net.Mail;
using System.Text.RegularExpressions;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Mensajeria.Resend;
using MesaPartes.Infrastructure.Mensajeria.Twilio;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

namespace MesaPartes.Infrastructure.Mensajeria;

/// <summary>
/// Selección por entorno y registro de los adaptadores reales de correo (Resend) y SMS (Twilio) (T102; enmienda 25, P157, R-228).
/// Los adaptadores falsos solo existen en <c>Development</c> y <c>Testing</c>. En cualquier otro entorno se exige Resend y, con el
/// canal SMS encendido (<c>Mensajeria:CanalSms</c>, enmienda 30, R-232), también Twilio; la API no arranca si falta su
/// configuración y el mensaje nombra la configuración, nunca su valor (falla cerrada, como R-210).
/// </summary>
/// <remarks>
/// Nombres de configuración (en Render, variables de entorno con <c>__</c>): <c>Mensajeria:Correo:Remitente</c>,
/// <c>Mensajeria:Correo:Resend:ClaveDeApi</c>, <c>Mensajeria:Sms:Twilio:CuentaSid</c>, <c>Mensajeria:Sms:Twilio:ClaveDeApiSid</c>,
/// <c>Mensajeria:Sms:Twilio:SecretoDeApi</c> y, exactamente una de las dos, <c>Mensajeria:Sms:Twilio:ServicioDeMensajeriaSid</c> o
/// <c>Mensajeria:Sms:Twilio:NumeroRemitente</c> (T460, R-229).
/// </remarks>
public static partial class EnviadoresReales
{
    public const string ClaveUsarAdaptadoresFalsos = "Mensajeria:UsarAdaptadoresFalsos";
    public const string ClaveCanalSms = "Mensajeria:CanalSms";
    public const string ClaveRemitente = "Mensajeria:Correo:Remitente";
    public const string ClaveResend = "Mensajeria:Correo:Resend:ClaveDeApi";
    public const string ClaveCuentaSid = "Mensajeria:Sms:Twilio:CuentaSid";
    public const string ClaveClaveDeApiSid = "Mensajeria:Sms:Twilio:ClaveDeApiSid";
    public const string ClaveSecretoDeApi = "Mensajeria:Sms:Twilio:SecretoDeApi";
    public const string ClaveServicioDeMensajeriaSid = "Mensajeria:Sms:Twilio:ServicioDeMensajeriaSid";
    public const string ClaveNumeroRemitente = "Mensajeria:Sms:Twilio:NumeroRemitente";

    /// <summary>Tiempo de espera de cada envío (R-228). Un tiempo agotado es un fallo más y lo reintenta la bandeja de salida.</summary>
    public static readonly TimeSpan TiempoDeEspera = TimeSpan.FromSeconds(10);

    private static readonly string[] EntornosDeLosFalsos = ["Development", "Testing"];

    /// <summary>
    /// Estado del canal SMS (enmienda 30, P164, R-232): <c>Mensajeria:CanalSms</c> vale <c>Encendido</c> o <c>Apagado</c>, sin
    /// distinguir mayúsculas ni los espacios de los bordes. Ausente o vacío, apagado. Otro valor detiene el arranque en cualquier
    /// entorno; el mensaje nombra la configuración y los dos valores permitidos, nunca el valor leído (falla cerrada).
    /// </summary>
    public static OpcionesDeMensajeria LeerCanalSms(IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        var valor = configuracion[ClaveCanalSms]?.Trim();
        if (string.IsNullOrEmpty(valor) || string.Equals(valor, "Apagado", StringComparison.OrdinalIgnoreCase))
        {
            return OpcionesDeMensajeria.Apagado;
        }

        return string.Equals(valor, "Encendido", StringComparison.OrdinalIgnoreCase)
            ? OpcionesDeMensajeria.Encendido
            : throw new InvalidOperationException(
                $"La configuración {ClaveCanalSms} debe valer Encendido o Apagado (sin ella, el canal SMS está apagado). La API no arranca.");
    }

    /// <summary>
    /// <c>true</c> en <c>Development</c> y <c>Testing</c>, siempre. En otro entorno, <c>false</c>; y si
    /// <c>Mensajeria:UsarAdaptadoresFalsos</c> vale <c>true</c>, la API no arranca, porque con los falsos no se entrega nada.
    /// </summary>
    public static bool UsaAdaptadoresFalsos(IConfiguration configuracion, string entorno)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        if (EntornosDeLosFalsos.Contains(entorno, StringComparer.Ordinal))
        {
            return true;
        }

        if (configuracion.GetValue<bool>(ClaveUsarAdaptadoresFalsos))
        {
            throw new InvalidOperationException(
                $"{ClaveUsarAdaptadoresFalsos} = true solo se permite en Development y Testing (entorno actual: {entorno}); fuera de ellos el correo y el SMS se envían con Resend y Twilio. La API no arranca.");
        }

        return false;
    }

    /// <summary>
    /// Valida la configuración y registra Resend y Twilio como <see cref="IEnviadorDeCorreo"/> e <see cref="IEnviadorDeSms"/>. Con el
    /// canal SMS apagado (enmienda 30, el valor por defecto) Twilio no se exige ni se registra: el SMS es <see cref="EnviadorDeSmsApagado"/>. Cada
    /// cliente HTTP usa el manejador estándar de resiliencia que ServiceDefaults agrega a todo cliente (se configura ese, sin
    /// apilar otro) con 10 segundos de espera y <b>sin reintentar</b> los <c>POST</c>, porque el único reintento es el de la
    /// bandeja de salida; y no escribe los registros de solicitud, porque la ruta de Twilio lleva el SID de la cuenta.
    /// </summary>
    public static IServiceCollection AgregarEnviadoresReales(this IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        var dominioBase = Requerida(configuracion, "Plataforma:DominioBase");
        var resend = new OpcionesDeResend(
            Requerida(configuracion, ClaveResend),
            RemitenteDelDominio(Requerida(configuracion, ClaveRemitente), dominioBase));
        servicios.AddSingleton(resend);
        ConResilienciaPropia(servicios.AddHttpClient<IEnviadorDeCorreo, EnviadorDeCorreoResend>(
            EnviadorDeCorreoResend.NombreDelCliente, http => http.BaseAddress = new Uri(EnviadorDeCorreoResend.DireccionBase)));

        // Enmienda 30 (R-232): con el canal SMS apagado no se leen las variables de Twilio ni se llama a nadie.
        if (!LeerCanalSms(configuracion).SmsEncendido)
        {
            servicios.AddScoped<IEnviadorDeSms, EnviadorDeSmsApagado>();
            return servicios;
        }

        var (servicioDeMensajeriaSid, numeroRemitente) = RemitenteDeTwilio(configuracion);
        var twilio = new OpcionesDeTwilio(
            ConPrefijo(configuracion, ClaveCuentaSid, "AC"),
            ConPrefijo(configuracion, ClaveClaveDeApiSid, "SK"),
            Requerida(configuracion, ClaveSecretoDeApi),
            servicioDeMensajeriaSid,
            numeroRemitente);
        servicios.AddSingleton(twilio);
        ConResilienciaPropia(servicios.AddHttpClient<IEnviadorDeSms, EnviadorDeSmsTwilio>(
            EnviadorDeSmsTwilio.NombreDelCliente, http => http.BaseAddress = new Uri(EnviadorDeSmsTwilio.DireccionBase)));
        return servicios;
    }

    /// <summary>
    /// Quita el manejador de resiliencia que ServiceDefaults agrega a todo cliente y pone uno propio con la política de R-228. Ajustar
    /// las opciones <c>{cliente}-standard</c> no basta: una prueba con el manejador de los valores por defecto mostró que el
    /// <c>POST</c> se seguía reintentando. Sin registros de solicitud, porque la ruta de Twilio lleva el SID de la cuenta.
    /// </summary>
    private static void ConResilienciaPropia(IHttpClientBuilder cliente)
    {
        cliente.RemoveAllLoggers();
#pragma warning disable EXTEXP0001 // Es la forma documentada de cambiar la política de un cliente cuando ServiceDefaults la fija para todos.
        cliente.RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001
        cliente.AddStandardResilienceHandler(opciones =>
        {
            opciones.TotalRequestTimeout.Timeout = TiempoDeEspera;
            opciones.AttemptTimeout.Timeout = TiempoDeEspera;
            opciones.Retry.DisableForUnsafeHttpMethods();
        });
    }

    private static string Requerida(IConfiguration configuracion, string clave)
        => configuracion[clave] is { } valor && !string.IsNullOrWhiteSpace(valor)
            ? valor.Trim()
            : throw new InvalidOperationException(
                $"Falta la configuración {clave}; fuera de Development y Testing el correo y el SMS se envían con Resend y Twilio. La API no arranca.");

    private static string ConPrefijo(IConfiguration configuracion, string clave, string prefijo)
    {
        var valor = Requerida(configuracion, clave);
        return valor.StartsWith(prefijo, StringComparison.Ordinal)
            ? valor
            : throw new InvalidOperationException(
                $"La configuración {clave} debe empezar con {prefijo} (revise que no se cruzó con otro identificador de Twilio). La API no arranca.");
    }

    /// <summary>
    /// El remitente del SMS (T460, R-229): el <i>Messaging Service</i> (<c>MG…</c>) o un número de Twilio en E.164, exactamente
    /// uno de los dos. Si faltan ambos o están los dos, la API no arranca y el mensaje nombra las dos configuraciones sin valores.
    /// </summary>
    private static (string? ServicioDeMensajeriaSid, string? NumeroRemitente) RemitenteDeTwilio(IConfiguration configuracion)
    {
        var hayServicio = !string.IsNullOrWhiteSpace(configuracion[ClaveServicioDeMensajeriaSid]);
        var hayNumero = !string.IsNullOrWhiteSpace(configuracion[ClaveNumeroRemitente]);
        if (hayServicio == hayNumero)
        {
            throw new InvalidOperationException(
                $"Configure exactamente uno de {ClaveServicioDeMensajeriaSid} o {ClaveNumeroRemitente} (el remitente de los SMS de Twilio; hay {(hayServicio ? "los dos" : "ninguno")}). La API no arranca.");
        }

        if (hayServicio)
        {
            return (ConPrefijo(configuracion, ClaveServicioDeMensajeriaSid, "MG"), null);
        }

        var numero = Requerida(configuracion, ClaveNumeroRemitente);
        return NumeroE164().IsMatch(numero)
            ? (null, numero)
            : throw new InvalidOperationException(
                $"La configuración {ClaveNumeroRemitente} debe ser un número de Twilio en E.164: «+», el código del país y el número, sin espacios (de 8 a 15 dígitos). La API no arranca.");
    }

    [GeneratedRegex(@"^\+[1-9][0-9]{7,14}$", RegexOptions.CultureInvariant)]
    private static partial Regex NumeroE164();

    /// <summary>
    /// El remitente debe ser una dirección del dominio de la plataforma o de un subdominio suyo, como el subdominio de envío
    /// verificado en Resend (<c>correo.</c>, T459, R-229); con nombre visible o sin él. Un dominio que solo contiene el de la
    /// plataforma (<c>…win.otro.com</c> u <c>otro…win</c>) no es de la plataforma.
    /// </summary>
    private static string RemitenteDelDominio(string remitente, string dominioBase)
    {
        var deLaPlataforma = MailAddress.TryCreate(remitente, out var direccion)
            && (string.Equals(direccion.Host, dominioBase, StringComparison.OrdinalIgnoreCase)
                || direccion.Host.EndsWith("." + dominioBase, StringComparison.OrdinalIgnoreCase));
        return deLaPlataforma
            ? remitente
            : throw new InvalidOperationException(
                $"La configuración {ClaveRemitente} debe ser una dirección del dominio {dominioBase} o de un subdominio suyo, por ejemplo «Mesa de Partes Virtual <no-responder@correo.{dominioBase}>». La API no arranca.");
    }
}
