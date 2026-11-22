namespace MesaPartes.Domain.Legal;

/// <summary>
/// Texto legal versionado que la persona acepta al registrarse (FR-015, T034): términos de notificación electrónica,
/// tratamiento de datos personales y declaración jurada. Es una entidad de plataforma, común a todas las instituciones.
/// Es un contenedor de datos; las reglas de aceptación llegan con las tareas de la historia 2.
/// </summary>
public class TextoLegal
{
    public const string TipoTerminosNotificacion = "terminos_notificacion";

    public const string TipoDatosPersonales = "datos_personales";

    public const string TipoDeclaracionJurada = "declaracion_jurada";

    public Guid Id { get; set; }

    /// <summary>Uno de los tres tipos de esta clase.</summary>
    public string Tipo { get; set; } = string.Empty;

    /// <summary>Versión desde 1; única por tipo.</summary>
    public int Version { get; set; }

    public string Titulo { get; set; } = string.Empty;

    /// <summary>Texto que la API muestra a la persona.</summary>
    public string Contenido { get; set; } = string.Empty;

    /// <summary>Huella del contenido, para comprobar su integridad.</summary>
    public string ContenidoHash { get; set; } = string.Empty;

    public DateTimeOffset VigenteDesde { get; set; }
}
