using System.Globalization;
using MesaPartes.Application.Pagos;
using MesaPartes.Infrastructure.Pagos.Simulacion;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;

namespace MesaPartes.Infrastructure.Pagos;

/// <summary>
/// Registro de los pagos (T271, FR-224, FR-262, R-210). <c>MercadoPago:Modo</c> elige el adaptador: <c>Simulado</c> (pasarela en
/// memoria, firmador y simulador; <b>solo</b> en <c>Development</c> y <c>Testing</c>: en cualquier otro entorno la aplicación no
/// arranca), <c>Prueba</c> o <c>Produccion</c> (Mercado Pago real con <see cref="ClienteMercadoPago"/>, T270). Sin valor, es <c>Simulado</c> en desarrollo y pruebas y
/// <c>Produccion</c> en los demás entornos. Es el único tipo fuera de <c>Pagos.Simulacion</c> que alcanza el simulador.
/// </summary>
public static class InfraestructuraDePagos
{
    public const string ModoSimulado = "Simulado";
    public const string ModoPrueba = "Prueba";
    public const string ModoProduccion = "Produccion";

    private static readonly string[] EntornosDelSimulador = ["Development", "Testing"];

    public static IServiceCollection AgregarPagos(this IServiceCollection servicios, IConfiguration configuracion, string entorno)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        var permiteSimulador = EntornosDelSimulador.Contains(entorno, StringComparer.Ordinal);
        var modo = configuracion["MercadoPago:Modo"] is { Length: > 0 } elegido ? elegido : permiteSimulador ? ModoSimulado : ModoProduccion;
        switch (modo)
        {
            case ModoSimulado when !permiteSimulador:
                throw new InvalidOperationException(
                    $"MercadoPago:Modo = Simulado solo se permite en Development y Testing (entorno actual: {entorno}); la API no arranca.");
            case ModoSimulado:
                servicios.TryAddSingleton<PasarelaSimulada>();
                servicios.TryAddSingleton<IPasarelaDePagos>(proveedor => proveedor.GetRequiredService<PasarelaSimulada>());
                servicios.TryAddSingleton<FirmadorDeWebhooks>();
                servicios.TryAddScoped<ISimuladorDeMercadoPago, SimuladorDeMercadoPago>();
                break;
            case ModoPrueba or ModoProduccion:
                // T270: cliente real de la API de Orders. Prueba y Produccion usan la misma dirección; el modo lo decide el
                // token de la institución (cuenta de prueba o real), que viaja en cada llamada.
                AgregarClienteMercadoPago(servicios);
                break;
            default:
                throw new InvalidOperationException($"MercadoPago:Modo debe ser Simulado, Prueba o Produccion (es «{modo}»); la API no arranca.");
        }

        servicios.TryAddSingleton<IEnlacesDePago>(_ => new EnlacesDePago(
            configuracion["Plataforma:DominioBase"] ?? throw new InvalidOperationException("Falta la configuración Plataforma:DominioBase."),
            configuracion["Plataforma:Esquema"] ?? "https",
            configuracion.GetValue<int?>("Plataforma:Puerto")));
        servicios.TryAddScoped<IPagos, ServicioDePagos>();
        servicios.TryAddScoped<IProcesadorDeNotificacionesDePago, ProcesadorDeNotificacionesDePago>();
        servicios.TryAddScoped<ICredencialesDePago, ServicioDeCredencialesDePago>();
        return servicios;
    }

    /// <summary>
    /// <see cref="ClienteMercadoPago"/> con la política de R-201 sobre el manejador estándar de resiliencia que ServiceDefaults
    /// agrega a todo cliente HTTP (se configura ese, sin apilar otro): tiempo total de 8 s, reintentos con <i>jitter</i> y
    /// cortacircuitos solo en las llamadas idempotentes (<c>GET</c>); la creación de la orden (<c>POST</c>) no se reintenta aquí
    /// aunque lleve <c>X-Idempotency-Key</c>.
    /// </summary>
    private static void AgregarClienteMercadoPago(IServiceCollection servicios)
    {
        servicios.AddHttpClient<IPasarelaDePagos, ClienteMercadoPago>(
            ClienteMercadoPago.NombreDelCliente, http => http.BaseAddress = new Uri(ClienteMercadoPago.DireccionBase));
        servicios.Configure<HttpStandardResilienceOptions>($"{ClienteMercadoPago.NombreDelCliente}-standard", opciones =>
        {
            opciones.TotalRequestTimeout.Timeout = ClienteMercadoPago.TiempoDeEspera;
            opciones.AttemptTimeout.Timeout = ClienteMercadoPago.TiempoDeEspera;
            opciones.Retry.DisableForUnsafeHttpMethods();
        });
    }
}

/// <summary>Direcciones públicas del pago en el subdominio de la institución.</summary>
public sealed class EnlacesDePago(string dominioBase, string esquema, int? puerto) : IEnlacesDePago
{
    public string RetornoDePago(string subdominio, Guid expedienteId)
        => $"{Origen(subdominio)}/pago/retorno?expediente={expedienteId.ToString("D", CultureInfo.InvariantCulture)}";

    public string NotificacionDePago(string subdominio) => $"{Origen(subdominio)}/api/pagos/notificaciones/mercadopago";

    private string Origen(string subdominio)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subdominio);
        var conPuerto = puerto is { } p and not 80 and not 443 ? $":{p.ToString(CultureInfo.InvariantCulture)}" : string.Empty;
        return $"{esquema}://{subdominio.ToLowerInvariant()}.{dominioBase.ToLowerInvariant()}{conPuerto}";
    }
}
