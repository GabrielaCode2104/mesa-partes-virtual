using System.Globalization;
using MesaPartes.Application.Pagos;
using MesaPartes.Infrastructure.Pagos.Simulacion;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MesaPartes.Infrastructure.Pagos;

/// <summary>
/// Registro de los pagos (T271, FR-224, FR-262, R-210). <c>MercadoPago:Modo</c> elige el adaptador: <c>Simulado</c> (pasarela en
/// memoria, firmador y simulador; <b>solo</b> en <c>Development</c> y <c>Testing</c>: en cualquier otro entorno la aplicación no
/// arranca), <c>Prueba</c> o <c>Produccion</c> (Mercado Pago real). Sin valor, es <c>Simulado</c> en desarrollo y pruebas y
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
                // Hasta T270 (cliente de la API de Orders) no hay adaptador real: toda llamada responde «no disponible» (502 al
                // iniciar y 503 al webhook, que Mercado Pago reintenta) y nunca se aprueba nada.
                servicios.TryAddSingleton<IPasarelaDePagos, PasarelaNoDisponible>();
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

/// <summary>Adaptador de los modos reales mientras no exista el cliente de Mercado Pago (T270): nunca cobra ni aprueba.</summary>
public sealed class PasarelaNoDisponible : IPasarelaDePagos
{
    public bool EsSimulada => false;

    public Task<OrdenCreada> CrearOrdenAsync(string accessToken, SolicitudDeOrden solicitud, CancellationToken cancelacion)
        => throw new PasarelaNoDisponibleException("El cliente de Mercado Pago aún no está disponible.");

    public Task<OrdenConsultada?> ConsultarOrdenAsync(string accessToken, string ordenId, CancellationToken cancelacion)
        => throw new PasarelaNoDisponibleException("El cliente de Mercado Pago aún no está disponible.");

    public Task<CuentaDeMercadoPago?> VerificarCuentaAsync(string accessToken, CancellationToken cancelacion)
        => throw new PasarelaNoDisponibleException("El cliente de Mercado Pago aún no está disponible.");
}
