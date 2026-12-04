namespace MesaPartes.Domain.Expedientes;

/// <summary>Acciones de la tabla de transiciones (data-model.md, «Estados del expediente y transiciones permitidas»).</summary>
public static class AccionDeTransicion
{
    public const string PagoAprobado = "pago_aprobado";
    public const string ArchivoAutomatico = "archivo_automatico";
    public const string VerificarYDerivar = "verificar_y_derivar";
    public const string Observar = "observar";
    public const string Subsanar = "subsanar";
    public const string ArchivarNoPresentado = "archivar_no_presentado";
    public const string Tomar = "tomar";
    public const string Devolver = "devolver";
    public const string EnviarAAprobacion = "enviar_a_aprobacion";
    public const string Derivar = "derivar";
    public const string Resolver = "resolver";
    public const string Notificar = "notificar";
    public const string Archivar = "archivar";

    /// <summary>Todas las acciones de la tabla.</summary>
    public static IReadOnlyList<string> Todas { get; } =
    [
        PagoAprobado, ArchivoAutomatico, VerificarYDerivar, Observar, Subsanar, ArchivarNoPresentado, Tomar, Devolver,
        EnviarAAprobacion, Derivar, Resolver, Notificar, Archivar,
    ];
}

/// <summary>Fila de la tabla: desde qué estado, con qué acción y qué rol, y a qué estados puede llegar.</summary>
public sealed record Transicion(string Origen, string Accion, string Rol, IReadOnlyList<string> Destinos);

/// <summary>
/// Tabla de transiciones permitidas del expediente (FR-232, R-207), versionada con el código. Esqueleto de T279: se implementa
/// en T286.
/// </summary>
public static class TablaDeTransiciones
{
    /// <summary>Todas las filas de la tabla.</summary>
    public static IReadOnlyList<Transicion> Todas => throw new NotImplementedException("T286");

    /// <summary>Estados a los que puede llegar la acción; vacío si la combinación no está permitida.</summary>
    public static IReadOnlyList<string> Destinos(string origen, string accion, string rol) => throw new NotImplementedException("T286");

    /// <summary>Si la combinación de estado de origen, acción y rol está en la tabla.</summary>
    public static bool Permite(string origen, string accion, string rol) => throw new NotImplementedException("T286");
}
