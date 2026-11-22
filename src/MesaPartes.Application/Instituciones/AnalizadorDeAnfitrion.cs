using System.Text.RegularExpressions;
using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Instituciones;

/// <summary>Qué representa el anfitrión de una solicitud.</summary>
public enum TipoDeAnfitrion
{
    /// <summary>Acceso de administración de la plataforma (subdominio <c>admin</c>); solo superadministradores.</summary>
    Plataforma,

    /// <summary>Subdominio con formato de institución; falta comprobar que exista.</summary>
    Institucion,

    /// <summary>Pertenece al dominio pero no puede ser una institución: nombre reservado, formato inválido o sin subdominio.</summary>
    NoResuelve,
}

/// <summary>Resultado del análisis del anfitrión.</summary>
/// <param name="Tipo">Clase de anfitrión.</param>
/// <param name="Subdominio">Subdominio en minúsculas cuando <paramref name="Tipo"/> es <see cref="TipoDeAnfitrion.Institucion"/>.</param>
public sealed record AnfitrionAnalizado(TipoDeAnfitrion Tipo, string? Subdominio);

/// <summary>
/// Analiza el anfitrión original (<c>X-Forwarded-Host</c> que fija el Worker de Cloudflare) y decide si corresponde a la
/// plataforma, a una posible institución o a nada (R-02, FR-002, FR-004). Rechaza como <c>anfitrion_invalido</c> todo
/// valor ajeno al dominio de la plataforma o mal formado. Es una función pura: no consulta la base de datos.
/// </summary>
public sealed partial class AnalizadorDeAnfitrion
{
    /// <summary>Subdominio del acceso de administración de la plataforma.</summary>
    public const string SubdominioDePlataforma = "admin";

    /// <summary>Código del error para un anfitrión ajeno al dominio o mal formado.</summary>
    public const string CodigoAnfitrionInvalido = "anfitrion_invalido";

    /// <summary>Nombres reservados que no pueden ser el subdominio de una institución (FR-002).</summary>
    public static readonly IReadOnlySet<string> NombresReservados = new HashSet<string>(StringComparer.Ordinal)
    {
        "www", "api", "admin", "app", "mail", "static", "status",
    };

    private readonly string _dominioBase;

    public AnalizadorDeAnfitrion(string dominioBase)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dominioBase);
        var dominio = dominioBase.Trim().ToLowerInvariant().TrimEnd('.');
        if (!CaracteresDeAnfitrion().IsMatch(dominio) || dominio.StartsWith('.') || dominio.Contains("..", StringComparison.Ordinal))
        {
            throw new ArgumentException("El dominio base no es válido.", nameof(dominioBase));
        }

        _dominioBase = dominio;
    }

    public Resultado<AnfitrionAnalizado> Analizar(string? anfitrion)
    {
        if (string.IsNullOrWhiteSpace(anfitrion))
        {
            return Invalido("Falta el anfitrión de la solicitud.");
        }

        // Un valor con varias entradas (coma) o corchetes (IPv6) no puede venir del Worker.
        if (anfitrion.Contains(',', StringComparison.Ordinal) || anfitrion.Contains('[', StringComparison.Ordinal))
        {
            return Invalido("El anfitrión de la solicitud no es válido.");
        }

        var minusculas = anfitrion.Trim().ToLowerInvariant();
        var indicePuerto = minusculas.LastIndexOf(':');
        if (indicePuerto >= 0)
        {
            var puerto = minusculas[(indicePuerto + 1)..];
            if (puerto.Length == 0 || !puerto.All(char.IsAsciiDigit))
            {
                return Invalido("El puerto del anfitrión no es válido.");
            }

            minusculas = minusculas[..indicePuerto];
        }

        var nombre = minusculas.TrimEnd('.');
        if (nombre.Length == 0 || !CaracteresDeAnfitrion().IsMatch(nombre) || nombre.Contains("..", StringComparison.Ordinal))
        {
            return Invalido("El anfitrión de la solicitud no es válido.");
        }

        if (nombre == _dominioBase)
        {
            return Resultado.Exito(new AnfitrionAnalizado(TipoDeAnfitrion.NoResuelve, null));
        }

        var sufijo = "." + _dominioBase;
        if (!nombre.EndsWith(sufijo, StringComparison.Ordinal))
        {
            return Invalido("El anfitrión no pertenece al dominio de la plataforma.");
        }

        var subdominio = nombre[..^sufijo.Length];
        if (subdominio.Contains('.', StringComparison.Ordinal))
        {
            return Invalido("El anfitrión no tiene un solo nivel de subdominio.");
        }

        if (subdominio == SubdominioDePlataforma)
        {
            return Resultado.Exito(new AnfitrionAnalizado(TipoDeAnfitrion.Plataforma, null));
        }

        if (NombresReservados.Contains(subdominio) || !FormatoDeSubdominio().IsMatch(subdominio))
        {
            return Resultado.Exito(new AnfitrionAnalizado(TipoDeAnfitrion.NoResuelve, null));
        }

        return Resultado.Exito(new AnfitrionAnalizado(TipoDeAnfitrion.Institucion, subdominio));
    }

    private static Resultado<AnfitrionAnalizado> Invalido(string mensaje)
        => Resultado.Fallo<AnfitrionAnalizado>(ErrorDeDominio.Validacion(CodigoAnfitrionInvalido, mensaje));

    [GeneratedRegex("^[a-z0-9.-]+$")]
    private static partial Regex CaracteresDeAnfitrion();

    // Formato de FR-002: 3 a 30 caracteres, minúsculas, dígitos y guiones, sin guion al inicio ni al final.
    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,28}[a-z0-9]$")]
    private static partial Regex FormatoDeSubdominio();
}
