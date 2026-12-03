namespace MesaPartes.Domain.Pagos;

/// <summary>Los cuatro estados de un pago del spec (FR-222; data-model.md <c>pagos.estado</c>).</summary>
public static class EstadoDePago
{
    public const string Pendiente = "pendiente";
    public const string Aprobado = "aprobado";
    public const string Rechazado = "rechazado";
    public const string Reembolsado = "reembolsado";

    public static readonly IReadOnlyList<string> Todos = [Pendiente, Aprobado, Rechazado, Reembolsado];
}

/// <summary>
/// Modo con que se creó un pago (data-model.md <c>pagos.modo</c>, R-210): <c>simulado</c> solo en Development y Testing,
/// <c>prueba</c> con las cuentas de prueba de Mercado Pago y <c>produccion</c>.
/// </summary>
public static class ModoDePago
{
    public const string Simulado = "simulado";
    public const string Prueba = "prueba";
    public const string Produccion = "produccion";

    public static readonly IReadOnlyList<string> Todos = [Simulado, Prueba, Produccion];
}

/// <summary>Estado del spec que corresponde a lo que informa el proveedor, con la marca de revisión cuando no es concluyente.</summary>
public sealed record EstadoTraducido(string Estado, bool RequiereRevision);

/// <summary>Resultado de aplicar un estado a un pago: si cambió (solo entonces se aplican los efectos, R-202) y desde cuál.</summary>
public sealed record CambioDePago(bool CambioDeEstado, string EstadoAnterior, string EstadoNuevo);
