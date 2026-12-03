namespace MesaPartes.Domain.Pagos;

/// <summary>
/// <c>external_reference</c> de la orden (FR-218, R-202, R-222): <c>p</c> más el UUID del intento de pago sin guiones, en
/// minúsculas (33 caracteres, dentro del límite de 64 de Orders). No lleva datos personales; el pago apunta al expediente.
/// </summary>
public static class ReferenciaDeExpediente
{
    public const int Longitud = 33;

    public static string Desde(Guid pagoId) => "p" + pagoId.ToString("N");

    /// <summary>Lee una referencia con el formato exacto; cualquier otra forma no se acepta.</summary>
    public static bool TryLeer(string? referencia, out Guid pagoId)
    {
        pagoId = Guid.Empty;
        if (referencia is not { Length: Longitud } || referencia[0] != 'p')
        {
            return false;
        }

        var hex = referencia.AsSpan(1);
        foreach (var c in hex)
        {
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f')))
            {
                return false;
            }
        }

        return Guid.TryParseExact(hex, "N", out pagoId);
    }
}
