using System.Globalization;

namespace MesaPartes.Api.Configuracion;

/// <summary>
/// Puerto que indica el hospedaje (T451, enmienda 24, R-227). Render fija la variable <c>PORT</c> (10000 por defecto) y pide
/// escuchar en <c>0.0.0.0</c>. Sin <c>PORT</c> se conserva lo que fije el hospedaje (por ejemplo <c>ASPNETCORE_HTTP_PORTS</c>
/// de la imagen, o el perfil de lanzamiento en desarrollo). TLS lo termina Render: la API escucha en HTTP.
/// </summary>
public static class PuertoDelHospedaje
{
    public const string Variable = "PORT";

    /// <returns>La dirección de escucha, o <c>null</c> si no hay <c>PORT</c>.</returns>
    /// <exception cref="InvalidOperationException">Si <c>PORT</c> no es un número entre 1 y 65535.</exception>
    public static string? Url(IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);

        var texto = configuracion[Variable]?.Trim();
        if (string.IsNullOrEmpty(texto))
        {
            return null;
        }

        return int.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out var puerto) && puerto is >= 1 and <= 65535
            ? string.Create(CultureInfo.InvariantCulture, $"http://0.0.0.0:{puerto}")
            : throw new InvalidOperationException($"La variable {Variable} debe ser un puerto entre 1 y 65535; la API no puede arrancar.");
    }

    /// <summary>Si hay <c>PORT</c>, la API escucha solo en ese puerto.</summary>
    public static WebApplicationBuilder UsarPuertoDelHospedaje(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        if (Url(builder.Configuration) is { } url)
        {
            builder.WebHost.UseUrls(url);
        }

        return builder;
    }
}
