using System.Globalization;
using MesaPartes.Domain.Configuracion;

namespace MesaPartes.Domain.Expedientes;

/// <summary>
/// Número del expediente <c>AAAA-NNNNNN</c> (FR-210, R-204; data-model.md <c>expedientes.anio</c> y <c>expedientes.numero</c>):
/// correlativo por institución y año, con el año calculado en la hora de Lima y el número entre 1 y 999 999. El correlativo lo
/// entrega la tabla de contadores dentro de la transacción de presentación; este valor solo lo representa.
/// </summary>
public readonly record struct NumeroDeExpediente
{
    /// <summary>Mayor número de un año.</summary>
    public const int NumeroMaximo = 999_999;

    private NumeroDeExpediente(int anio, int numero)
    {
        Anio = anio;
        Numero = numero;
    }

    public int Anio { get; }

    public int Numero { get; }

    /// <summary>Crea el número; un año o un correlativo fuera de rango es un error de programación y lanza una excepción.</summary>
    public static NumeroDeExpediente Crear(int anio, int numero)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(anio, 2000);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(anio, 9999);
        ArgumentOutOfRangeException.ThrowIfLessThan(numero, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(numero, NumeroMaximo);
        return new NumeroDeExpediente(anio, numero);
    }

    /// <summary>Lee un número escrito con el formato completo <c>AAAA-NNNNNN</c>.</summary>
    public static bool TryLeer(string? texto, out NumeroDeExpediente numero)
    {
        numero = default;
        if (texto is not { Length: 11 } || texto[4] != '-'
            || !int.TryParse(texto.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var anio)
            || !int.TryParse(texto.AsSpan(5, 6), NumberStyles.None, CultureInfo.InvariantCulture, out var correlativo)
            || anio < 2000 || correlativo < 1)
        {
            return false;
        }

        numero = new NumeroDeExpediente(anio, correlativo);
        return true;
    }

    /// <summary>Año al que pertenece una presentación: el del instante en la hora de Lima (a las 00:00 del 1 de enero cambia).</summary>
    public static int AnioEnLima(DateTimeOffset instante) => CalendarioDeLima.HoraDeLima(instante).Year;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Anio:D4}-{Numero:D6}");
}
