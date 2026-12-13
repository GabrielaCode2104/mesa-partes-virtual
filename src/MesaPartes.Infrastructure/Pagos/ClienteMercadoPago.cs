using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MesaPartes.Application.Pagos;

namespace MesaPartes.Infrastructure.Pagos;

/// <summary>
/// Cliente real de la API de <b>Orders</b> de Mercado Pago Checkout Pro (T270; R-201, R-222). Tres llamadas: crear la orden
/// (<c>POST /v1/orders</c>), consultarla (<c>GET /v1/orders/{id}</c>) y verificar la cuenta (<c>GET /users/me</c>). El token de
/// acceso <b>de la institución</b> viaja en cada solicitud y nunca queda en el <see cref="HttpClient"/> (principio II). La orden
/// no lleva moneda (la fija la cuenta y se comprueba al consultar), ni URL de notificación (se configura en el panel de la
/// institución), ni datos del solicitante (Ley 29733). Todo fallo del proveedor sale como
/// <see cref="PasarelaNoDisponibleException"/>, sin el token en el mensaje. El estado del pago nunca sale de la URL de retorno:
/// solo de esta consulta, que el procesador hace tras un webhook con firma válida (FR-219, FR-220).
/// </summary>
public sealed class ClienteMercadoPago(HttpClient http) : IPasarelaDePagos
{
    /// <summary>Nombre del cliente HTTP con su propia política de resiliencia.</summary>
    public const string NombreDelCliente = "MercadoPago";

    /// <summary>Dirección de la API de Mercado Pago (la misma para el modo de prueba y el de producción; decide el token).</summary>
    public const string DireccionBase = "https://api.mercadopago.com/";

    /// <summary>Tiempo de espera total de cada llamada (R-201); el webhook debe responder antes de 22 s.</summary>
    public static readonly TimeSpan TiempoDeEspera = TimeSpan.FromSeconds(8);

    /// <summary>Vigencia de la orden: 24 horas (R-201).</summary>
    private const string Vigencia = "P1D";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public bool EsSimulada => false;

    public async Task<OrdenCreada> CrearOrdenAsync(string accessToken, SolicitudDeOrden solicitud, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        var total = solicitud.Monto.ToString();
        var cuerpo = new CuerpoDeOrden(
            "online",
            "manual",
            total,
            solicitud.Referencia,
            Vigencia,
            [new PartidaDeOrden(solicitud.Concepto, total, 1)],
            new ConfiguracionDeOrden(new RetornoDeOrden(solicitud.UrlDeRetorno, solicitud.UrlDeRetorno, solicitud.UrlDeRetorno, "approved")));

        using var peticion = Peticion(HttpMethod.Post, "v1/orders", accessToken);
        peticion.Headers.Add("X-Idempotency-Key", solicitud.ClaveDeIdempotencia.ToString("D", CultureInfo.InvariantCulture));
        peticion.Content = JsonContent.Create(cuerpo, options: Json);

        using var respuesta = await EnviarAsync(peticion, "crear la orden", cancelacion);
        if (!respuesta.IsSuccessStatusCode)
        {
            // 409 idempotency_key_already_used incluido: no se puede recuperar la orden, y la persona reintenta con otro intento.
            throw NoDisponible("crear la orden", respuesta.StatusCode);
        }

        var orden = await LeerAsync<OrdenRespuesta>(respuesta, "crear la orden", cancelacion);
        if (string.IsNullOrWhiteSpace(orden.Id) || !Uri.TryCreate(orden.CheckoutUrl, UriKind.Absolute, out var pagina) || pagina.Scheme != Uri.UriSchemeHttps)
        {
            throw new PasarelaNoDisponibleException("Mercado Pago creó la orden sin identificador o sin página de pago (checkout_url) segura.");
        }

        return new OrdenCreada(orden.Id, orden.CheckoutUrl!);
    }

    public async Task<OrdenConsultada?> ConsultarOrdenAsync(string accessToken, string ordenId, CancellationToken cancelacion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ordenId);
        using var peticion = Peticion(HttpMethod.Get, "v1/orders/" + Uri.EscapeDataString(ordenId), accessToken);
        using var respuesta = await EnviarAsync(peticion, "consultar la orden", cancelacion);
        if (respuesta.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        if (!respuesta.IsSuccessStatusCode)
        {
            // 401, 429 y 5xx: el webhook responde 503 y Mercado Pago reintenta; nunca se aprueba sin la consulta.
            throw NoDisponible("consultar la orden", respuesta.StatusCode);
        }

        var orden = await LeerAsync<OrdenRespuesta>(respuesta, "consultar la orden", cancelacion);
        var pago = PagoDeLaOrden(orden);
        return new OrdenConsultada(
            orden.Id ?? ordenId,
            orden.Status,
            orden.StatusDetail,
            orden.ExternalReference,
            Monto(orden.TotalAmount),
            orden.Currency,
            pago?.Id,
            Medio(pago?.PaymentMethod));
    }

    public async Task<CuentaDeMercadoPago?> VerificarCuentaAsync(string accessToken, CancellationToken cancelacion)
    {
        using var peticion = Peticion(HttpMethod.Get, "users/me", accessToken);
        using var respuesta = await EnviarAsync(peticion, "verificar la cuenta", cancelacion);
        if (respuesta.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return null;
        }

        if (!respuesta.IsSuccessStatusCode)
        {
            throw NoDisponible("verificar la cuenta", respuesta.StatusCode);
        }

        var cuenta = await LeerAsync<CuentaRespuesta>(respuesta, "verificar la cuenta", cancelacion);
        return string.IsNullOrWhiteSpace(cuenta.SiteId) ? null : new CuentaDeMercadoPago(cuenta.SiteId);
    }

    /// <summary>Solicitud con el token de la institución solo en ella (nunca en <c>DefaultRequestHeaders</c>).</summary>
    private static HttpRequestMessage Peticion(HttpMethod metodo, string ruta, string accessToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        var peticion = new HttpRequestMessage(metodo, new Uri(ruta, UriKind.Relative));
        peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        peticion.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return peticion;
    }

    private async Task<HttpResponseMessage> EnviarAsync(HttpRequestMessage peticion, string operacion, CancellationToken cancelacion)
    {
        try
        {
            return await http.SendAsync(peticion, HttpCompletionOption.ResponseContentRead, cancelacion);
        }
        catch (OperationCanceledException) when (cancelacion.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or TimeoutException
                                       or Polly.CircuitBreaker.BrokenCircuitException or Polly.Timeout.TimeoutRejectedException)
        {
            // Sin conexión, tiempo agotado o cortacircuitos abierto. La excepción interna no se adjunta: no lleva el token, pero
            // tampoco aporta nada a quien la lee y así el mensaje queda bajo control.
            throw new PasarelaNoDisponibleException($"Mercado Pago no respondió al {operacion} ({ex.GetType().Name}).");
        }
    }

    private static async Task<T> LeerAsync<T>(HttpResponseMessage respuesta, string operacion, CancellationToken cancelacion)
    {
        try
        {
            return await respuesta.Content.ReadFromJsonAsync<T>(Json, cancelacion)
                ?? throw new PasarelaNoDisponibleException($"Mercado Pago respondió vacío al {operacion}.");
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new PasarelaNoDisponibleException($"Mercado Pago respondió algo que no es la respuesta esperada al {operacion}.");
        }
    }

    private static PasarelaNoDisponibleException NoDisponible(string operacion, HttpStatusCode estado)
        => new($"Mercado Pago respondió {(int)estado} al {operacion}.");

    /// <summary>El pago cuyo estado es el de la orden (con varios intentos, el que la resolvió); si no hay, el último.</summary>
    private static PagoRespuesta? PagoDeLaOrden(OrdenRespuesta orden)
    {
        var pagos = orden.Transactions?.Payments;
        if (pagos is not { Count: > 0 })
        {
            return null;
        }

        return pagos.LastOrDefault(p => p.Status == orden.Status && p.StatusDetail == orden.StatusDetail)
            ?? pagos.LastOrDefault(p => p.Status == orden.Status)
            ?? pagos[^1];
    }

    /// <summary>El medio que traduce <c>MedioDePago</c>: Yape por su identificador, los demás por su tipo (<c>credit_card</c>…).</summary>
    private static string? Medio(MedioRespuesta? medio)
        => medio is null ? null : string.Equals(medio.Id, "yape", StringComparison.OrdinalIgnoreCase) ? "yape" : medio.Type ?? medio.Id;

    /// <summary>El monto llega como texto (<c>"25.50"</c>) o como número; si no se puede leer queda nulo y nunca coincide.</summary>
    private static decimal? Monto(JsonElement? valor)
        => valor switch
        {
            { ValueKind: JsonValueKind.Number } numero when numero.TryGetDecimal(out var monto) => monto,
            { ValueKind: JsonValueKind.String } texto when decimal.TryParse(
                texto.GetString(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var monto) => monto,
            _ => null,
        };

    // ---- Forma de los mensajes (solo lo que el sistema usa) ----

    private sealed record CuerpoDeOrden(
        string Type,
        [property: JsonPropertyName("processing_mode")] string ProcessingMode,
        [property: JsonPropertyName("total_amount")] string TotalAmount,
        [property: JsonPropertyName("external_reference")] string ExternalReference,
        [property: JsonPropertyName("expiration_time")] string ExpirationTime,
        IReadOnlyList<PartidaDeOrden> Items,
        ConfiguracionDeOrden Config);

    private sealed record PartidaDeOrden(
        string Title,
        [property: JsonPropertyName("unit_price")] string UnitPrice,
        int Quantity);

    private sealed record ConfiguracionDeOrden(RetornoDeOrden Online);

    private sealed record RetornoDeOrden(
        [property: JsonPropertyName("success_url")] string SuccessUrl,
        [property: JsonPropertyName("failure_url")] string FailureUrl,
        [property: JsonPropertyName("pending_url")] string PendingUrl,
        [property: JsonPropertyName("auto_return")] string AutoReturn);

    private sealed record OrdenRespuesta(
        string? Id,
        string? Status,
        [property: JsonPropertyName("status_detail")] string? StatusDetail,
        [property: JsonPropertyName("external_reference")] string? ExternalReference,
        [property: JsonPropertyName("total_amount")] JsonElement? TotalAmount,
        string? Currency,
        [property: JsonPropertyName("checkout_url")] string? CheckoutUrl,
        TransaccionesRespuesta? Transactions);

    private sealed record TransaccionesRespuesta(IReadOnlyList<PagoRespuesta>? Payments);

    private sealed record PagoRespuesta(
        string? Id,
        string? Status,
        [property: JsonPropertyName("status_detail")] string? StatusDetail,
        [property: JsonPropertyName("payment_method")] MedioRespuesta? PaymentMethod);

    private sealed record MedioRespuesta(string? Id, string? Type);

    private sealed record CuentaRespuesta([property: JsonPropertyName("site_id")] string? SiteId);
}
