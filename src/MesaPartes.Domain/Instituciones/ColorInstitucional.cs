using System.Globalization;
using System.Text.RegularExpressions;
using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Instituciones;

/// <summary>
/// Color institucional <c>#RRGGBB</c> con razón de contraste de al menos 4,5:1 frente al pergamino <c>#F3EBDD</c> (FR-006,
/// WCAG 2.1 AA para texto), calculada con la fórmula de luminancia relativa de WCAG. El cliente usa el mismo cálculo para la
/// vista previa, pero la regla definitiva es la del servidor.
/// </summary>
public sealed partial record ColorInstitucional
{
    /// <summary>Color de fondo de la aplicación contra el que se mide el contraste.</summary>
    public const string Pergamino = "#F3EBDD";

    /// <summary>Razón de contraste mínima (WCAG 2.1 AA para texto normal).</summary>
    public const double ContrasteMinimo = 4.5;

    private ColorInstitucional(string valor)
    {
        Valor = valor;
    }

    /// <summary>Color normalizado: <c>#</c> y seis dígitos hexadecimales en mayúsculas.</summary>
    public string Valor { get; }

    /// <summary>Razón de contraste de este color frente al pergamino.</summary>
    public double RazonDeContrasteConElPergamino => RazonDeContraste(Valor, Pergamino);

    /// <summary>Errores: <c>validacion</c> (formato) y <c>contraste_insuficiente</c>.</summary>
    public static Resultado<ColorInstitucional> Crear(string? valor)
    {
        var normalizado = (valor ?? string.Empty).Trim().ToUpperInvariant();
        if (!Formato().IsMatch(normalizado))
        {
            return Resultado.Fallo<ColorInstitucional>(
                ErrorDeDominio.Validacion("validacion", "El color debe ser hexadecimal con el formato #RRGGBB."));
        }

        return RazonDeContraste(normalizado, Pergamino) >= ContrasteMinimo
            ? Resultado.Exito(new ColorInstitucional(normalizado))
            : Resultado.Fallo<ColorInstitucional>(ErrorDeDominio.Validacion(
                "contraste_insuficiente", "El color no tiene el contraste mínimo de 4,5:1 frente al fondo de la aplicación."));
    }

    /// <summary>Razón de contraste de WCAG entre dos colores <c>#RRGGBB</c>: de 1 (iguales) a 21 (negro sobre blanco).</summary>
    public static double RazonDeContraste(string colorA, string colorB)
    {
        var luminanciaA = LuminanciaRelativa(colorA);
        var luminanciaB = LuminanciaRelativa(colorB);
        var (mayor, menor) = luminanciaA >= luminanciaB ? (luminanciaA, luminanciaB) : (luminanciaB, luminanciaA);
        return (mayor + 0.05) / (menor + 0.05);
    }

    private static double LuminanciaRelativa(string color)
    {
        ArgumentNullException.ThrowIfNull(color);
        if (!Formato().IsMatch(color))
        {
            throw new ArgumentException("El color debe tener el formato #RRGGBB.", nameof(color));
        }

        var rojo = Linealizar(int.Parse(color.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        var verde = Linealizar(int.Parse(color.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        var azul = Linealizar(int.Parse(color.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        return (0.2126 * rojo) + (0.7152 * verde) + (0.0722 * azul);
    }

    private static double Linealizar(int canal)
    {
        var c = canal / 255.0;
        return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex Formato();
}
