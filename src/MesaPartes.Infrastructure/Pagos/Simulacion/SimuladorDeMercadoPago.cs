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
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>Pago simulado</title>
            <style>{EstiloDeLaPagina}</style>
            </head>
            <body>
            <div class="franja" role="note">Simulación. No se cobra dinero real.</div>
            <main>
            <h1>Pago simulado</h1>
            <p>Pago de S/ {monto} por {concepto}.</p>
            <p>Esta página reemplaza a Mercado Pago en desarrollo y en pruebas.</p>
            <h2>Elija el resultado</h2>
            <ul class="resultados">
            <li><a class="boton boton-principal" href="{enlace}/resultado/aprobado">Aprobar</a></li>
            <li><a class="boton" href="{enlace}/resultado/rechazado">Rechazar</a></li>
            <li><a class="boton" href="{enlace}/resultado/pendiente">Dejar pendiente</a></li>
            </ul>
            </main>
            </body>
            </html>
            """;
    }

    /// <summary>
    /// Estilo de la aplicación (T381, FR-289, observación 22): la paleta y las tipografías de <c>tokens.css</c>. Sin espacio después de
    /// los dos puntos del CSS para que no se confunda con un texto para una persona.
    /// </summary>
    private const string EstiloDeLaPagina = """
        body{margin:0;background:#f3ebdd;color:#3b2a1a;font-family:"Source Serif 4","Source Serif 4 Variable",Georgia,serif;font-size:1.125rem;line-height:1.6}
        .franja{width:100%;box-sizing:border-box;padding:.75rem 1rem;background:#7a2e22;color:#fbf6ec;font-weight:700;text-align:center}
        main{max-width:32rem;margin:0 auto;padding:1.5rem 1rem}
        h1,h2{font-family:"Libre Baskerville",Georgia,serif;line-height:1.3}
        h1{font-size:1.5rem;margin:0 0 1rem}
        h2{font-size:1.125rem;margin:1.5rem 0 .75rem}
        .resultados{list-style:none;margin:0;padding:0;display:flex;flex-direction:column;gap:.75rem}
        .boton{display:block;box-sizing:border-box;min-height:2.75rem;padding:.75rem 1rem;border:2px solid #c9b793;border-radius:.5rem;background:#fbf6ec;color:#3b2a1a;font-weight:600;text-align:center;text-decoration:none}
        .boton-principal{border-color:#2f4a3a;background:#2f4a3a;color:#fbf6ec}
        .boton:focus-visible{outline:2px solid #3b2a1a;outline-offset:2px}
        """;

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
