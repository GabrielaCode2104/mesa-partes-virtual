namespace MesaPartes.Application.Pagos;

/// <summary>Lo que pide <c>POST /dev/mercadopago/simular</c> (contrato <c>simularWebhook</c>).</summary>
/// <param name="Resultado"><c>aprobado</c>, <c>rechazado</c>, <c>pendiente</c> o <c>reembolsado</c>.</param>
/// <param name="Firma"><c>valida</c> (por defecto), <c>invalida</c> o <c>antigua</c>.</param>
/// <param name="Repeticiones">Cuántas veces se envía el mismo mensaje (1 a 20).</param>
public sealed record SimulacionDeWebhook(string OrdenId, string Resultado, string? Firma, int? Repeticiones);

/// <summary>
/// Simulador de Mercado Pago para <c>Development</c> y <c>Testing</c> (FR-224, FR-262, R-210): fija el resultado de una orden de la
/// pasarela simulada y entrega al procesador real del webhook un mensaje firmado con el secreto de la institución, como lo haría
/// Mercado Pago. Solo lo registra Infrastructure en esos entornos; en cualquier otro no existe.
/// </summary>
public interface ISimuladorDeMercadoPago
{
    /// <summary>Página de pago simulada de la orden; nulo si la orden no existe.</summary>
    string? PaginaDePago(string ordenId);

    /// <summary>Dirección de retorno guardada al crear la orden; nulo si la orden no existe.</summary>
    string? RetornoDe(string ordenId);

    /// <summary>Simula el resultado y devuelve el código HTTP que habría respondido el webhook en cada repetición.</summary>
    Task<IReadOnlyList<int>> SimularAsync(SimulacionDeWebhook simulacion, CancellationToken cancelacion);
}

/// <summary>Traducción única del resultado de una notificación a la respuesta HTTP del webhook (R-202).</summary>
public static class RespuestaDeNotificacion
{
    public static int CodigoHttp(ResultadoDeNotificacion resultado) => resultado switch
    {
        ResultadoDeNotificacion.FirmaInvalida => 401,
        ResultadoDeNotificacion.ProveedorNoDisponible => 503,
        _ => 200,
    };
}
