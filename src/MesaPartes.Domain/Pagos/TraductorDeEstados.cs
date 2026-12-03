namespace MesaPartes.Domain.Pagos;

/// <summary>
/// Traduce los estados de Mercado Pago a los cuatro del spec, siempre en el servidor (FR-219, FR-222). La tabla vigente es la de
/// la <b>orden</b> (R-222); la de los pagos (R-201) sirve para leer <c>transactions.payments[]</c>. Lo desconocido nunca aprueba:
/// queda <c>pendiente</c> con <c>requiere_revision</c>.
/// </summary>
public static class TraductorDeEstados
{
    private static readonly EstadoTraducido Desconocido = new(EstadoDePago.Pendiente, true);

    /// <summary>Estado de un pago de Mercado Pago (R-201).</summary>
    public static EstadoTraducido DePago(string? status) => status switch
    {
        "approved" => new(EstadoDePago.Aprobado, false),
        "pending" or "in_process" or "authorized" or "in_mediation" => new(EstadoDePago.Pendiente, false),
        "rejected" or "cancelled" => new(EstadoDePago.Rechazado, false),
        "refunded" => new(EstadoDePago.Reembolsado, false),
        "charged_back" => new(EstadoDePago.Aprobado, true),
        _ => Desconocido,
    };

    /// <summary>Estado de una orden de Mercado Pago (R-222). Solo <c>processed/accredited</c> aprueba sin revisión.</summary>
    public static EstadoTraducido DeOrden(string? status, string? statusDetail) => status switch
    {
        "processed" when statusDetail == "accredited" => new(EstadoDePago.Aprobado, false),
        "processed" when statusDetail == "partially_refunded" => new(EstadoDePago.Aprobado, true),
        "created" or "action_required" or "processing" => new(EstadoDePago.Pendiente, false),
        "failed" or "canceled" => new(EstadoDePago.Rechazado, false),
        "refunded" => new(EstadoDePago.Reembolsado, false),
        _ => Desconocido,
    };

    /// <summary>Motivo de un rechazo en lenguaje simple para la pantalla 43 (RNF-16).</summary>
    public static string MotivoDeRechazo(string? statusDetail) => statusDetail switch
    {
        "insufficient_amount" => "La tarjeta no tiene fondos suficientes.",
        "rejected_by_issuer" => "El banco emisor rechazó el pago.",
        "bad_filled_card_data" => "Los datos de la tarjeta no son correctos.",
        "high_risk" => "El pago fue rechazado por seguridad. Intente con otro medio de pago.",
        "canceled" or "expired" => "El pago fue cancelado o venció sin completarse.",
        _ => "El pago no se pudo completar.",
    };
}
