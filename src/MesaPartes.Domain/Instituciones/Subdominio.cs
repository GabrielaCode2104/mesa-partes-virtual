using System.Text.RegularExpressions;
using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Instituciones;

/// <summary>
/// Reglas del subdominio de una institución (FR-002): de 3 a 30 caracteres, minúsculas, dígitos y guiones, sin guion al inicio ni
/// al final, y que no sea uno de los nombres reservados. La unicidad la garantiza la base de datos (índice único). Es una función
/// pura; la base de datos repite estas reglas con restricciones <c>CHECK</c> (T033).
/// </summary>
public static partial class Subdominio
{
    public const int LongitudMinima = 3;

    public const int LongitudMaxima = 30;

    /// <summary>Código del error para un subdominio reservado.</summary>
    public const string CodigoReservado = "subdominio_reservado";

    /// <summary>
    /// Nombres que no pueden ser el subdominio de una institución (FR-002). <c>admin</c> es el acceso de la plataforma y
    /// <c>correo</c>, el subdominio de envío verificado en Resend (enmienda 27 del módulo 2, P161).
    /// </summary>
    public static readonly IReadOnlySet<string> NombresReservados = new HashSet<string>(StringComparer.Ordinal)
    {
        "www", "api", "admin", "app", "mail", "static", "status", "correo",
    };

    /// <summary>Indica si el valor es un nombre reservado (sin distinguir mayúsculas).</summary>
    public static bool EsReservado(string? valor)
        => valor is not null && NombresReservados.Contains(valor.Trim().ToLowerInvariant());

    /// <summary>
    /// Valida el subdominio y lo devuelve normalizado (sin espacios en los extremos y en minúsculas, porque los nombres de
    /// anfitrión no distinguen mayúsculas). Errores: <c>subdominio_reservado</c> y <c>validacion</c> (formato).
    /// </summary>
    public static Resultado<string> Validar(string? valor)
    {
        var normalizado = (valor ?? string.Empty).Trim().ToLowerInvariant();

        if (NombresReservados.Contains(normalizado))
        {
            return Resultado.Fallo<string>(ErrorDeDominio.Validacion(CodigoReservado, "Ese subdominio está reservado."));
        }

        return Formato().IsMatch(normalizado)
            ? Resultado.Exito(normalizado)
            : Resultado.Fallo<string>(ErrorDeDominio.Validacion(
                "validacion", "El subdominio debe tener de 3 a 30 letras minúsculas, dígitos o guiones, sin guion al inicio ni al final."));
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,28}[a-z0-9]$")]
    private static partial Regex Formato();
}
