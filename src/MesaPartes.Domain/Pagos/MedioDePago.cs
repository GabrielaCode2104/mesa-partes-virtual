namespace MesaPartes.Domain.Pagos;

/// <summary>
/// Medio de pago en categorías simples (enmienda 9, FR-283; contrato <c>MedioDePago</c>). Se traduce del medio que informa
/// Mercado Pago y guarda <see cref="Pago.MedioPago"/>. Nunca lleva datos de la tarjeta ni del celular. Lo desconocido es
/// <see cref="Otro"/>, para no mostrar nunca un código del proveedor.
/// </summary>
public static class MedioDePago
{
    public const string Tarjeta = "tarjeta";
    public const string Yape = "yape";
    public const string DineroEnCuenta = "dinero_en_cuenta";
    public const string Otro = "otro";

    public static readonly IReadOnlyList<string> Todos = [Tarjeta, Yape, DineroEnCuenta, Otro];

    private static readonly Dictionary<string, string> DelProveedor = new(StringComparer.OrdinalIgnoreCase)
    {
        ["credit_card"] = Tarjeta,
        ["debit_card"] = Tarjeta,
        ["prepaid_card"] = Tarjeta,
        ["yape"] = Yape,
        ["account_money"] = DineroEnCuenta,
    };

    /// <summary>Traduce el medio de Mercado Pago (<c>credit_card</c>, <c>debit_card</c>, <c>yape</c>, <c>account_money</c>…).</summary>
    public static string Traducir(string? medioDelProveedor)
        => medioDelProveedor is not null && DelProveedor.TryGetValue(medioDelProveedor.Trim(), out var medio) ? medio : Otro;
}
