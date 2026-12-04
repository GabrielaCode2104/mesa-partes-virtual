using MesaPartes.Domain.Seguridad;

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
/// Tabla de transiciones permitidas del expediente (FR-232, R-207), versionada con el código: la de <c>data-model.md</c>, «Estados
/// del expediente y transiciones permitidas». Cualquier otra combinación se rechaza con <c>transicion_no_permitida</c>.
/// «Personal» es mesa de partes, responsable de área y director; el administrador de la institución y el superadministrador no
/// mueven expedientes. El área de quien actúa la comprueba el expediente o Application, no la tabla.
/// </summary>
public static class TablaDeTransiciones
{
    private static readonly string[] Personal = [Roles.MesaDePartes, Roles.ResponsableDeArea, Roles.Director];

    private static readonly string[] Notificadores = [Roles.MesaDePartes, Roles.ResponsableDeArea];

    /// <summary>Todas las filas de la tabla.</summary>
    public static IReadOnlyList<Transicion> Todas { get; } = Construir();

    private static readonly Dictionary<(string, string, string), IReadOnlyList<string>> PorClave =
        Todas.ToDictionary(t => (t.Origen, t.Accion, t.Rol), t => t.Destinos);

    /// <summary>Estados a los que puede llegar la acción; vacío si la combinación no está permitida.</summary>
    public static IReadOnlyList<string> Destinos(string origen, string accion, string rol)
        => PorClave.TryGetValue((origen, accion, rol), out var destinos) ? destinos : [];

    /// <summary>Si la combinación de estado de origen, acción y rol está en la tabla.</summary>
    public static bool Permite(string origen, string accion, string rol) => PorClave.ContainsKey((origen, accion, rol));

    private static List<Transicion> Construir()
    {
        const string Sistema = Expediente.RolDelSistema;
        string[] haciaAtras = [EstadoDeExpediente.Derivado, EstadoDeExpediente.EnRevision];

        var filas = new List<Transicion>
        {
            new(EstadoDeExpediente.PendientePago, AccionDeTransicion.PagoAprobado, Sistema, [EstadoDeExpediente.EnRevision]),
            new(EstadoDeExpediente.PendientePago, AccionDeTransicion.ArchivoAutomatico, Sistema, [EstadoDeExpediente.Archivado]),
            new(EstadoDeExpediente.EnRevision, AccionDeTransicion.VerificarYDerivar, Roles.MesaDePartes, [EstadoDeExpediente.Derivado]),
            new(EstadoDeExpediente.EnRevision, AccionDeTransicion.Observar, Roles.MesaDePartes, [EstadoDeExpediente.Observado]),
            new(EstadoDeExpediente.Observado, AccionDeTransicion.Subsanar, Roles.Administrado, [EstadoDeExpediente.EnRevision]),
            new(EstadoDeExpediente.Observado, AccionDeTransicion.ArchivarNoPresentado, Roles.MesaDePartes, [EstadoDeExpediente.Archivado]),
            new(EstadoDeExpediente.Derivado, AccionDeTransicion.Tomar, Roles.ResponsableDeArea, [EstadoDeExpediente.EnAtencion]),
            new(EstadoDeExpediente.Derivado, AccionDeTransicion.Devolver, Roles.ResponsableDeArea, haciaAtras),
            new(EstadoDeExpediente.EnAtencion, AccionDeTransicion.Devolver, Roles.ResponsableDeArea, haciaAtras),
            new(EstadoDeExpediente.EnAtencion, AccionDeTransicion.EnviarAAprobacion, Roles.ResponsableDeArea, [EstadoDeExpediente.ParaAprobacion]),
            new(EstadoDeExpediente.EnAtencion, AccionDeTransicion.Derivar, Roles.ResponsableDeArea, [EstadoDeExpediente.Derivado]),
            new(EstadoDeExpediente.ParaAprobacion, AccionDeTransicion.Resolver, Roles.Director, [EstadoDeExpediente.Resuelto]),
            new(EstadoDeExpediente.ParaAprobacion, AccionDeTransicion.Devolver, Roles.Director, [EstadoDeExpediente.EnAtencion]),
        };

        filas.AddRange(Notificadores.Select(rol =>
            new Transicion(EstadoDeExpediente.Resuelto, AccionDeTransicion.Notificar, rol, [EstadoDeExpediente.Notificado])));
        filas.AddRange(Personal.Select(rol =>
            new Transicion(EstadoDeExpediente.Resuelto, AccionDeTransicion.Devolver, rol, [EstadoDeExpediente.EnAtencion])));
        filas.AddRange(Personal.Select(rol =>
            new Transicion(EstadoDeExpediente.Notificado, AccionDeTransicion.Archivar, rol, [EstadoDeExpediente.Archivado])));
        return filas;
    }
}
