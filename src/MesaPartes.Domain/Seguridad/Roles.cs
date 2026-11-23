namespace MesaPartes.Domain.Seguridad;

/// <summary>Roles del sistema (FR-024). Los valores son estables: viajan en la sesión y en la autorización.</summary>
public static class Roles
{
    public const string Administrado = "administrado";
    public const string MesaDePartes = "mesa_partes";
    public const string ResponsableDeArea = "responsable_area";
    public const string Director = "director";
    public const string AdministradorDeInstitucion = "administrador_institucion";
    public const string Superadministrador = "superadministrador";

    /// <summary>Todos los roles.</summary>
    public static IReadOnlyList<string> Todos { get; } =
    [
        Administrado, MesaDePartes, ResponsableDeArea, Director, AdministradorDeInstitucion, Superadministrador,
    ];

    /// <summary>Roles del personal de una institución (vigencias de sesión del personal, R-03).</summary>
    public static bool EsDePersonal(string rol)
        => rol is MesaDePartes or ResponsableDeArea or Director or AdministradorDeInstitucion;

    public static bool EsValido(string? rol) => rol is not null && Todos.Contains(rol);
}

/// <summary>Estados de una sesión de servidor (R-03, <c>data-model.md</c> «sesiones»).</summary>
public static class EstadosDeSesion
{
    /// <summary>La contraseña fue correcta; solo falta el segundo factor.</summary>
    public const string PendienteSegundoFactor = "pendiente_segundo_factor";

    /// <summary>Personal o superadministrador sin segundo factor: la sesión solo permite configurarlo (FR-022, FR-043).</summary>
    public const string PendienteConfigurar = "pendiente_configurar";

    public const string Activa = "activa";

    public const string Revocada = "revocada";

    public static bool EsPendiente(string estado) => estado is PendienteSegundoFactor or PendienteConfigurar;
}
