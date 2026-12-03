namespace MesaPartes.Domain.Compartido;

/// <summary>
/// Registro de una tarea que corre una sola vez por institución (T386, enmienda 10, FR-276, R-226; data-model.md
/// <c>ejecuciones_unicas.*</c>, de solo inserción). La clave primaria <c>(institucion_id, clave)</c> impide que corra dos veces,
/// aunque dos instancias lo intenten a la vez. No guarda datos personales.
/// </summary>
public sealed class EjecucionUnica : IPerteneceAInstitucion
{
    /// <summary>Longitud máxima de la clave.</summary>
    public const int LongitudMaximaDeLaClave = 100;

    private EjecucionUnica()
    {
    }

    public Guid InstitucionId { get; private set; }

    /// <summary>Clave de la tarea, por ejemplo <c>plazos.dias_habiles_r223</c>.</summary>
    public string Clave { get; private set; } = string.Empty;

    public DateTimeOffset EjecutadaEn { get; private set; }

    /// <summary>Cuántos registros cambió la tarea en la institución.</summary>
    public int Cantidad { get; private set; }

    public static EjecucionUnica Registrar(Guid institucionId, string clave, DateTimeOffset ejecutadaEn, int cantidad)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clave);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(clave.Length, LongitudMaximaDeLaClave);
        ArgumentOutOfRangeException.ThrowIfNegative(cantidad);
        return new EjecucionUnica { InstitucionId = institucionId, Clave = clave, EjecutadaEn = ejecutadaEn, Cantidad = cantidad };
    }
}
