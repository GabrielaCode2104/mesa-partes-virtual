using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Configuracion;

/// <summary>
/// Fecha sin atención de una institución (T121, FR-031). No se pueden crear, editar ni eliminar con fecha anterior a hoy en
/// <c>America/Lima</c> (R-18). Único por institución y fecha.
/// </summary>
public class DiaInhabil : IPerteneceAInstitucion
{
    public const int MotivoMinimo = 3;

    public const int MotivoMaximo = 150;

    public Guid Id { get; set; }

    public Guid InstitucionId { get; set; }

    public DateOnly Fecha { get; set; }

    public string Motivo { get; set; } = string.Empty;

    /// <summary>
    /// Crea un día inhábil validando que la fecha no sea anterior a <paramref name="hoy"/> y que el motivo tenga entre 3 y 150
    /// caracteres (se recortan los espacios de los extremos). Errores: <c>fecha_pasada</c> y <c>validacion</c>.
    /// </summary>
    public static Resultado<DiaInhabil> Crear(DateOnly fecha, string? motivo, DateOnly hoy)
    {
        if (fecha < hoy)
        {
            return Resultado.Fallo<DiaInhabil>(ErrorDeFechaPasada);
        }

        var texto = motivo?.Trim() ?? string.Empty;
        if (texto.Length is < MotivoMinimo or > MotivoMaximo)
        {
            return Resultado.Fallo<DiaInhabil>(ErrorDeDominio.Validacion(
                "validacion", $"El motivo debe tener entre {MotivoMinimo} y {MotivoMaximo} caracteres."));
        }

        return Resultado.Exito(new DiaInhabil { Fecha = fecha, Motivo = texto });
    }

    /// <summary>Un día inhábil solo se edita o elimina mientras su fecha no sea anterior a hoy.</summary>
    public static bool PuedeModificarse(DateOnly fecha, DateOnly hoy) => fecha >= hoy;

    /// <summary>Error de una fecha anterior a hoy (<c>fecha_pasada</c>).</summary>
    public static ErrorDeDominio ErrorDeFechaPasada { get; } = ErrorDeDominio.Validacion(
        "fecha_pasada", "No se pueden registrar, editar ni eliminar días inhábiles con una fecha que ya pasó. Elija hoy o una fecha futura.");
}

/// <summary>
/// El día calendario de la institución es el de <c>America/Lima</c> (R-18): UTC-5 todo el año, porque el Perú no usa horario de
/// verano. Se calcula con el reloj del puerto para poder simularlo en las pruebas.
/// </summary>
public static class CalendarioDeLima
{
    private static readonly TimeSpan DesfaseDeLima = TimeSpan.FromHours(-5);

    /// <summary>Fecha de hoy en Lima según el reloj.</summary>
    public static DateOnly Hoy(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        return DateOnly.FromDateTime(HoraDeLima(reloj.AhoraUtc));
    }

    /// <summary>Fecha y hora de pared en Lima de un instante.</summary>
    public static DateTime HoraDeLima(DateTimeOffset instante) => instante.ToOffset(DesfaseDeLima).DateTime;

    /// <summary>Instante UTC que corresponde a una fecha y una hora de pared en Lima (operación inversa de <see cref="HoraDeLima"/>).</summary>
    public static DateTimeOffset InstanteUtc(DateOnly fecha, TimeOnly hora)
        => new DateTimeOffset(fecha.ToDateTime(hora), DesfaseDeLima).ToUniversalTime();
}
