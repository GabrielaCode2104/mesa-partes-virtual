using System.Globalization;
using System.Net;
using MesaPartes.Application.Pagos;

namespace MesaPartes.Infrastructure.Pagos.Simulacion;

/// <summary>
/// Simulador de Mercado Pago (R-210): fija el resultado de la orden en la <see cref="PasarelaSimulada"/> y entrega al procesador
/// <b>real</b> del webhook la notificación firmada con el secreto de la institución activa, tantas veces como se pida y con el
/// mismo <c>x-request-id</c> (para ensayar la idempotencia). Sin credenciales, el procesador la rechaza como lo haría el endpoint.
/// </summary>
public sealed class SimuladorDeMercadoPago(
    PasarelaSimulada pasarela,
    FirmadorDeWebhooks firmador,
    IRepositorioDePagos repositorio,
    IProcesadorDeNotificacionesDePago procesador) : ISimuladorDeMercadoPago
{
    private const int MaximoDeRepeticiones = 20;

    public string? PaginaDePago(string ordenId)
    {
        if (pasarela.Orden(ordenId) is not { } orden)
        {
            return null;
        }

        var concepto = WebUtility.HtmlEncode(orden.Concepto);
        var monto = orden.Monto.ToString("0.00", CultureInfo.InvariantCulture);
        // Relativo a .../checkout/{ordenId}: el último segmento se reemplaza, así que se repite el identificador.
        var enlace = WebUtility.HtmlEncode(Uri.EscapeDataString(ordenId));
        return $"""
            <!DOCTYPE html>
            <html lang="es">
            <head><meta charset="utf-8"><title>Pago simulado</title></head>
            <body>
            <main>
            <h1>Pago simulado (solo desarrollo)</h1>
            <p>Pago de S/ {monto} por {concepto}.</p>
            <p>Esta página reemplaza a Mercado Pago en desarrollo. Elija el resultado:</p>
            <ul>
            <li><a href="{enlace}/resultado/aprobado">Aprobar</a></li>
            <li><a href="{enlace}/resultado/rechazado">Rechazar</a></li>
            <li><a href="{enlace}/resultado/pendiente">Dejar pendiente</a></li>
            </ul>
            </main>
            </body>
            </html>
            """;
    }

    public string? RetornoDe(string ordenId) => pasarela.Orden(ordenId)?.UrlDeRetorno;

    public async Task<IReadOnlyList<int>> SimularAsync(SimulacionDeWebhook simulacion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(simulacion);
        if (!pasarela.Resolver(simulacion.OrdenId, simulacion.Resultado))
        {
            return [];
        }

        var credenciales = await repositorio.CredencialesAsync(cancelacion);
        var secreto = credenciales?.WebhookSecretEnClaro is { Length: > 0 } s ? s : "sin-credenciales";
        var requestId = Guid.NewGuid().ToString();
        var repeticiones = Math.Clamp(simulacion.Repeticiones ?? 1, 1, MaximoDeRepeticiones);
        var codigos = new List<int>(repeticiones);
        for (var i = 0; i < repeticiones; i++)
        {
            var notificacion = firmador.Firmar(simulacion.OrdenId, secreto, requestId, simulacion.Firma ?? FirmadorDeWebhooks.FirmaValida);
            codigos.Add(RespuestaDeNotificacion.CodigoHttp(await procesador.ProcesarAsync(notificacion, cancelacion)));
        }

        return codigos;
    }
}
