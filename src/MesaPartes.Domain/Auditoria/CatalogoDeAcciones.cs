namespace MesaPartes.Domain.Auditoria;

/// <summary>
/// Catálogo cerrado de acciones de auditoría de <c>data-model.md</c> (FR-036, R-12). Cada acción es
/// <c>entidad.evento</c> en minúsculas y no contiene datos personales. Los eventos diferidos por la enmienda 3
/// (corrección de subdominio, identidad visual por el administrador, cambio de contacto, recuperación con espera,
/// altas y bajas de superadministradores por la interfaz y corrección de identidad) no forman parte de esta entrega.
/// </summary>
public static class CatalogoDeAcciones
{
    // Instituciones (FR-001, FR-003).
    public const string InstitucionRegistrada = "institucion.registrada";
    public const string InstitucionEditada = "institucion.editada";
    public const string InstitucionDesactivada = "institucion.desactivada";
    public const string InstitucionReactivada = "institucion.reactivada";

    // Usuarios y casilla (FR-007, FR-014, FR-015).
    public const string UsuarioRegistrado = "usuario.registrado";
    public const string UsuarioCasillaActivada = "usuario.casilla_activada";
    public const string UsuarioAceptacionesRegistradas = "usuario.aceptaciones_registradas";

    /// <summary>Intento de registrar un DNI que ya tiene cuenta; la entidad es la cuenta existente y no lleva el DNI (FR-049).</summary>
    public const string UsuarioRegistroRechazadoPorDni = "usuario.registro_rechazado_por_dni";

    /// <summary>Intento de registrar un correo que ya usa otra cuenta; la entidad es esa cuenta y no lleva el correo (FR-049).</summary>
    public const string UsuarioRegistroRechazadoPorCorreo = "usuario.registro_rechazado_por_correo";

    // Sesiones (FR-018, FR-020).
    public const string SesionIniciada = "sesion.iniciada";
    public const string SesionFallida = "sesion.fallida";
    public const string SesionBloqueo = "sesion.bloqueo";
    public const string SesionCerrada = "sesion.cerrada";
    public const string SesionRevocada = "sesion.revocada";

    // Contraseñas (FR-019, FR-045).
    public const string ContrasenaCambiada = "contrasena.cambiada";
    public const string ContrasenaRestablecida = "contrasena.restablecida";

    // Segundo factor (FR-021 a FR-023, FR-040).
    public const string SegundoFactorActivado = "segundo_factor.activado";
    public const string SegundoFactorDesactivado = "segundo_factor.desactivado";
    public const string SegundoFactorCodigoDeRecuperacionUsado = "segundo_factor.codigo_recuperacion_usado";
    public const string SegundoFactorRestablecidoPorAdministrador = "segundo_factor.restablecido_por_administrador";
    public const string SegundoFactorRestablecidoPorSuperadministrador = "segundo_factor.restablecido_por_superadministrador";

    // Invitaciones y personal (FR-028, FR-029).
    public const string PersonalInvitacionActivada = "personal.invitacion_activada";
    public const string PersonalInvitacionRechazada = "personal.invitacion_rechazada";
    public const string PersonalAlta = "personal.alta";
    public const string PersonalModificado = "personal.modificado";
    public const string PersonalBaja = "personal.baja";
    public const string PersonalRolCambiado = "personal.rol_cambiado";

    /// <summary>Búsqueda por DNI para restablecer el segundo factor de un administrado; la fila no lleva el DNI (FR-023).</summary>
    public const string AdministradoBusquedaParaRestablecimiento = "administrado.busqueda_para_restablecimiento";

    // Áreas, horario y días inhábiles (FR-027, FR-030, FR-031).
    public const string AreaCreada = "area.creada";
    public const string AreaEditada = "area.editada";
    public const string AreaDesactivada = "area.desactivada";
    public const string HorarioActualizado = "horario.actualizado";
    public const string DiaInhabilCreado = "dia_inhabil.creado";
    public const string DiaInhabilEditado = "dia_inhabil.editado";
    public const string DiaInhabilEliminado = "dia_inhabil.eliminado";

    /// <summary>Todas las acciones del catálogo.</summary>
    public static IReadOnlyList<string> Todas { get; } =
    [
        InstitucionRegistrada, InstitucionEditada, InstitucionDesactivada, InstitucionReactivada,
        UsuarioRegistrado, UsuarioCasillaActivada, UsuarioAceptacionesRegistradas,
        UsuarioRegistroRechazadoPorDni, UsuarioRegistroRechazadoPorCorreo,
        SesionIniciada, SesionFallida, SesionBloqueo, SesionCerrada, SesionRevocada,
        ContrasenaCambiada, ContrasenaRestablecida,
        SegundoFactorActivado, SegundoFactorDesactivado, SegundoFactorCodigoDeRecuperacionUsado,
        PersonalInvitacionActivada, PersonalInvitacionRechazada,
        SegundoFactorRestablecidoPorAdministrador, SegundoFactorRestablecidoPorSuperadministrador,
        AdministradoBusquedaParaRestablecimiento,
        PersonalAlta, PersonalModificado, PersonalBaja, PersonalRolCambiado,
        AreaCreada, AreaEditada, AreaDesactivada,
        HorarioActualizado, DiaInhabilCreado, DiaInhabilEditado, DiaInhabilEliminado,
    ];

    private static readonly HashSet<string> Conjunto = new(Todas, StringComparer.Ordinal);

    /// <summary>Indica si la acción pertenece al catálogo (comparación exacta: mayúsculas y espacios no se corrigen).</summary>
    public static bool EsValida(string? accion) => accion is not null && Conjunto.Contains(accion);
}
