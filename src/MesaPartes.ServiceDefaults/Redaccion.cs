using System.Diagnostics;
using System.Text.RegularExpressions;
using OpenTelemetry;
using OpenTelemetry.Logs;

namespace MesaPartes.ServiceDefaults;

/// <summary>
/// Redacción de datos personales y credenciales en registros y trazas (T066, RNF-12, R-20, FR-035). Es una red de
/// seguridad: el código no debe registrar estos datos y las pruebas lo comprueban, pero si un mensaje de excepción o de una
/// biblioteca los incluye, este filtro los reemplaza antes de exportar.
/// </summary>
public static partial class Redaccion
{
    public const string Reemplazo = "[REDACTADO]";

    /// <summary>Atributos de traza que nunca se exportan: encabezados con credenciales y la consulta de la URL.</summary>
    private static readonly string[] AtributosProhibidos =
    [
        "http.request.header.cookie", "http.request.header.authorization", "http.request.header.x-origin-secret",
        "http.response.header.set-cookie", "url.query", "http.request.header.x-requested-with-token",
    ];

    /// <summary>Reemplaza correos, bloques de 8 o 9 dígitos (DNI y celular), credenciales y la cookie de sesión.</summary>
    public static string? Redactar(string? texto)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return texto;
        }

        var resultado = Credenciales().Replace(texto, "$1" + Reemplazo);
        resultado = Correo().Replace(resultado, Reemplazo);
        return Digitos().Replace(resultado, Reemplazo);
    }

    /// <summary>Indica si un atributo de traza se elimina por completo.</summary>
    public static bool EsAtributoProhibido(string clave)
        => AtributosProhibidos.Contains(clave, StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"(?i)((?:authorization[:=]\s*)?bearer\s+|authorization[:=]\s*|cookie[:=]\s*|__Host-mpv_sesion=|x-origin-secret[:=]\s*|token=)[^\s;,""']+")]
    private static partial Regex Credenciales();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}")]
    private static partial Regex Correo();

    [GeneratedRegex(@"(?<!\d)\d{8,9}(?!\d)")]
    private static partial Regex Digitos();
}

/// <summary>Procesador de registros que aplica <see cref="Redaccion"/> al mensaje antes de exportarlo.</summary>
public sealed class ProcesadorDeRedaccionDeRegistros : BaseProcessor<LogRecord>
{
    public override void OnEnd(LogRecord data)
    {
        ArgumentNullException.ThrowIfNull(data);
        data.FormattedMessage = Redaccion.Redactar(data.FormattedMessage);
        if (data.Body is { } cuerpo)
        {
            data.Body = Redaccion.Redactar(cuerpo);
        }

        if (data.Attributes is { } atributos)
        {
            data.Attributes = [.. atributos.Select(a => a.Value is string valor
                ? new KeyValuePair<string, object?>(a.Key, Redaccion.Redactar(valor))
                : a)];
        }

        if (data.Exception is not null)
        {
            // El mensaje de la excepción puede traer datos; se conserva solo su tipo.
            data.Exception = new InvalidOperationException($"{data.Exception.GetType().Name}: {Redaccion.Redactar(data.Exception.Message)}");
        }
    }
}

/// <summary>Procesador de trazas que elimina atributos con credenciales y redacta los demás valores de texto.</summary>
public sealed class ProcesadorDeRedaccionDeTrazas : BaseProcessor<Activity>
{
    public override void OnEnd(Activity data)
    {
        ArgumentNullException.ThrowIfNull(data);
        foreach (var etiqueta in data.TagObjects.ToList())
        {
            if (Redaccion.EsAtributoProhibido(etiqueta.Key))
            {
                data.SetTag(etiqueta.Key, null);
            }
            else if (etiqueta.Value is string valor && Redaccion.Redactar(valor) is { } redactado && redactado != valor)
            {
                data.SetTag(etiqueta.Key, redactado);
            }
        }
    }
}
