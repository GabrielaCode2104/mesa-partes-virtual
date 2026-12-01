using System.Text.RegularExpressions;
using MesaPartes.Application.Puertos;

namespace MesaPartes.Application.Mensajeria;

/// <summary>
/// Implementación de <see cref="IConstructorDeEnlaces"/>. Valida el subdominio y el token (alfabeto seguro para una URL)
/// para que un valor malicioso no pueda cambiar el anfitrión ni inyectar parámetros.
/// </summary>
public sealed partial class ConstructorDeEnlaces : IConstructorDeEnlaces
{
    private readonly string _dominioBase;
    private readonly string _esquema;
    private readonly int? _puerto;

    /// <param name="dominioBase">Por ejemplo <c>mesadepartesvirtual.win</c> (en desarrollo, <c>mpv.localhost</c>).</param>
    /// <param name="esquema"><c>https</c> en producción; <c>http</c> solo en desarrollo.</param>
    /// <param name="puerto">Solo para desarrollo local.</param>
    public ConstructorDeEnlaces(string dominioBase, string esquema = "https", int? puerto = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dominioBase);
        if (esquema is not ("https" or "http"))
        {
            throw new ArgumentException("El esquema debe ser https o http.", nameof(esquema));
        }

        if (!DominioValido().IsMatch(dominioBase))
        {
            throw new ArgumentException("El dominio base no es válido.", nameof(dominioBase));
        }

        _dominioBase = dominioBase.ToLowerInvariant();
        _esquema = esquema;
        _puerto = puerto;
    }

    public string EnlaceDeInvitacion(string subdominio, string token) => Construir(subdominio, "/invitacion", token);

    public string EnlaceDeRestablecimiento(string subdominio, string token)
        => Construir(subdominio, "/restablecer-contrasena", token);

    private string Construir(string subdominio, string ruta, string token)
    {
        if (string.IsNullOrEmpty(subdominio) || !SubdominioValido().IsMatch(subdominio))
        {
            throw new ArgumentException("El subdominio no es válido.", nameof(subdominio));
        }

        if (string.IsNullOrEmpty(token) || !TokenValido().IsMatch(token))
        {
            throw new ArgumentException("El token tiene caracteres no permitidos.", nameof(token));
        }

        var puerto = _puerto is { } p ? $":{p}" : string.Empty;
        return $"{_esquema}://{subdominio.ToLowerInvariant()}.{_dominioBase}{puerto}{ruta}#token={token}";
    }

    [GeneratedRegex("^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?$", RegexOptions.IgnoreCase)]
    private static partial Regex SubdominioValido();

    [GeneratedRegex("^[A-Za-z0-9._~-]{16,512}$")]
    private static partial Regex TokenValido();

    [GeneratedRegex("^[a-z0-9]([a-z0-9.-]*[a-z0-9])?$", RegexOptions.IgnoreCase)]
    private static partial Regex DominioValido();
}
