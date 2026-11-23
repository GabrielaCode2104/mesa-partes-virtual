using System.Diagnostics;
using OpenTelemetry;

namespace MesaPartes.ServiceDefaults;

/// <summary>
/// Atributos de observabilidad propios (T068, RNF-12, R-20). La institución se identifica en trazas y registros solo por
/// su identificador (un UUID), nunca por su nombre ni por datos de las personas que la usan.
/// </summary>
public static class AtributosDeObservabilidad
{
    /// <summary>Atributo con el identificador de la institución de la solicitud.</summary>
    public const string InstitucionId = "mpv.institucion_id";

    /// <summary>Marca la actividad actual (la solicitud en curso) con el identificador de la institución resuelta.</summary>
    public static void EtiquetarInstitucion(Guid institucionId)
        => Activity.Current?.SetTag(InstitucionId, institucionId.ToString("D"));
}

/// <summary>
/// Filtro de trazas que impide registrar cuerpos de solicitudes y respuestas (T068, RNF-12): los cuerpos llevan DNI,
/// correos, celulares, contraseñas y códigos. Aunque ninguna instrumentación los captura por defecto, este filtro
/// quita cualquier atributo de cuerpo que una instrumentación futura o una configuración agregue antes de exportar.
/// </summary>
public sealed class ProcesadorSinCuerposDeSolicitud : BaseProcessor<Activity>
{
    private static readonly string[] PrefijosProhibidos =
    [
        "http.request.body",
        "http.response.body",
        "http.request.content",
        "http.response.content",
        "http.request.payload",
        "http.response.payload",
    ];

    public override void OnEnd(Activity data)
    {
        ArgumentNullException.ThrowIfNull(data);

        var prohibidos = data.TagObjects
            .Select(etiqueta => etiqueta.Key)
            .Where(EsDeCuerpo)
            .ToList();
        foreach (var clave in prohibidos)
        {
            data.SetTag(clave, null);
        }
    }

    /// <summary>Indica si el atributo guarda el cuerpo de una solicitud o respuesta.</summary>
    public static bool EsDeCuerpo(string clave)
        => PrefijosProhibidos.Any(prefijo => clave.StartsWith(prefijo, StringComparison.OrdinalIgnoreCase));
}
