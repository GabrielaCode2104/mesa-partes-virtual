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

    // Enmienda 32 (FR-303): tras la firma el expediente vuelve a mesa de partes y solo ella notifica.
    private static readonly string[] Notificadores = [Roles.MesaDePartes];

    /// <summary>Roles que atienden los estados <c>derivado</c> y <c>en_atencion</c>, siempre en su propia área.</summary>
    public static IReadOnlyList<string> AtiendenSuArea { get; } = [Roles.ResponsableDeArea, Roles.Director];

    /// <summary>
    /// Si en este estado la persona solo actúa en su área: el responsable de área siempre, y el director cuando atiende lo
    /// derivado o en atención (enmienda 19, FR-237); para aprobar y firmar el director ve toda la institución.
    /// </summary>
    public static bool ExigeSuArea(string estado, string rol)
        => rol == Roles.ResponsableDeArea
            || (rol == Roles.Director && estado is EstadoDeExpediente.Derivado or EstadoDeExpediente.EnAtencion);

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
            new(EstadoDeExpediente.ParaAprobacion, AccionDeTransicion.Resolver, Roles.Director, [EstadoDeExpediente.Resuelto]),
            new(EstadoDeExpediente.ParaAprobacion, AccionDeTransicion.Devolver, Roles.Director, [EstadoDeExpediente.EnAtencion]),
        };

        // El responsable de área y, desde la enmienda 19 (FR-237), el director con área atienden lo derivado a su área.
        foreach (var rol in AtiendenSuArea)
        {
            filas.AddRange(
            [
                new(EstadoDeExpediente.Derivado, AccionDeTransicion.Tomar, rol, [EstadoDeExpediente.EnAtencion]),
                new(EstadoDeExpediente.Derivado, AccionDeTransicion.Devolver, rol, haciaAtras),
                new(EstadoDeExpediente.EnAtencion, AccionDeTransicion.Devolver, rol, haciaAtras),
                new(EstadoDeExpediente.EnAtencion, AccionDeTransicion.EnviarAAprobacion, rol, [EstadoDeExpediente.ParaAprobacion]),
                new(EstadoDeExpediente.EnAtencion, AccionDeTransicion.Derivar, rol, [EstadoDeExpediente.Derivado]),
            ]);
        }

        filas.AddRange(Notificadores.Select(rol =>
            new Transicion(EstadoDeExpediente.Resuelto, AccionDeTransicion.Notificar, rol, [EstadoDeExpediente.Notificado])));
        // Enmienda 32 (FR-318): un expediente resuelto ya no se devuelve; la respuesta firmada no se corrige ni se vuelve a firmar.
        filas.AddRange(Personal.Select(rol =>
            new Transicion(EstadoDeExpediente.Notificado, AccionDeTransicion.Archivar, rol, [EstadoDeExpediente.Archivado])));
        return filas;
    }
}
