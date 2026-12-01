using System.Globalization;

namespace MesaPartes.Domain.Compartido;

/// <summary>
/// Monto en soles (PEN): no negativo, con a lo sumo dos decimales y que cabe en <c>numeric(10,2)</c> (FR-203). Nunca se redondea:
/// un monto con más decimales se rechaza para que el costo congelado (FR-217) y el monto que informa Mercado Pago (FR-219) se
/// comparen por igualdad exacta.
/// </summary>
public readonly record struct Dinero
{
    /// <summary>Mayor monto que cabe en <c>numeric(10,2)</c>.</summary>
    public const decimal Maximo = 99_999_999.99m;

    /// <summary>Moneda única del sistema.</summary>
    public const string Moneda = "PEN";

    private Dinero(decimal monto)
    {
        // Se normaliza a dos decimales para que 30, 30.0 y 30.00 sean el mismo valor con la misma representación.
        Monto = decimal.Round(monto, 2, MidpointRounding.ToEven);
    }

    /// <summary>Monto gratuito (S/ 0.00).</summary>
    public static Dinero Cero => default;

    /// <summary>Monto en soles con dos decimales.</summary>
    public decimal Monto { get; }

    public bool EsGratuito => Monto == 0m;

    /// <summary>Errores: <c>monto_negativo</c>, <c>monto_con_mas_de_dos_decimales</c> y <c>monto_demasiado_grande</c>.</summary>
    public static Resultado<Dinero> Crear(decimal monto)
    {
        if (monto < 0m)
        {
            return Resultado.Fallo<Dinero>(ErrorDeDominio.Validacion("monto_negativo", "El monto no puede ser negativo."));
        }

        if (decimal.Round(monto, 2, MidpointRounding.ToZero) != monto)
        {
            return Resultado.Fallo<Dinero>(ErrorDeDominio.Validacion(
                "monto_con_mas_de_dos_decimales", "El monto debe tener como máximo dos decimales."));
        }

        return monto > Maximo
            ? Resultado.Fallo<Dinero>(ErrorDeDominio.Validacion("monto_demasiado_grande", "El monto supera el máximo permitido."))
            : Resultado.Exito(new Dinero(monto));
    }

    /// <summary>Compara de forma exacta con el monto que informa el proveedor de pagos (sin tolerancia ni redondeo).</summary>
    public bool CoincideCon(decimal montoInformado) => Monto == montoInformado;

    /// <summary>Texto con punto decimal y dos decimales, sin depender de la cultura (por ejemplo <c>30.00</c>).</summary>
    public override string ToString() => Monto.ToString("0.00", CultureInfo.InvariantCulture);
}
