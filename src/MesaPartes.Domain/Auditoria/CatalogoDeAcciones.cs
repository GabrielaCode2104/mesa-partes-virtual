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

    // ---------- Módulo 2 (data-model.md, «Catálogo de acciones de auditoría (nuevas)»; FR-252) ----------

    // Trámites del TUPA (FR-201, FR-206, FR-271). La advertencia del DNI no lleva el valor.
    public const string TramiteCreado = "tramite.creado";
    public const string TramiteEditado = "tramite.editado";
    public const string TramiteActivado = "tramite.activado";
    public const string TramiteDesactivado = "tramite.desactivado";
    public const string TramiteSemillaCargada = "tramite.semilla_cargada";
    public const string TramiteAdvertenciaDni = "tramite.advertencia_dni";

    /// <summary>Horario rechazado por tener trámites activos; el motivo es <c>horario_con_tramites_activos</c> (FR-264).</summary>
    public const string HorarioActualizacionRechazada = "horario.actualizacion_rechazada";

    // Presentación y adjuntos (FR-207, FR-209, FR-214, FR-260, FR-261).
    public const string ExpedientePresentado = "expediente.presentado";
    public const string ExpedientePresentacionRechazada = "expediente.presentacion_rechazada";
    public const string AdjuntoSubido = "adjunto.subido";
    public const string AdjuntoDescargado = "adjunto.descargado";
    public const string AdjuntoRechazado = "adjunto.rechazado";

    // Pagos y webhooks (FR-216 a FR-223, FR-265).
    public const string PagoIniciado = "pago.iniciado";
    public const string PagoAprobado = "pago.aprobado";
    public const string PagoRechazado = "pago.rechazado";
    public const string PagoPendiente = "pago.pendiente";
    public const string PagoRequiereRevision = "pago.requiere_revision";
    public const string PagoTardioRegistrado = "pago.tardio_registrado";

    /// <summary>Firma inválida o fuera de tolerancia; se registra sin el cuerpo del mensaje (FR-219).</summary>
    public const string PagoWebhookRechazado = "pago.webhook_rechazado";

    /// <summary>Referencia, monto o moneda distintos entre el expediente y Mercado Pago (FR-219).</summary>
    public const string PagoWebhookDiscrepancia = "pago.webhook_discrepancia";

    /// <summary>Cambio de las credenciales de pago; nunca registra los valores (FR-223).</summary>
    public const string CredencialesPagoActualizadas = "credenciales_pago.actualizadas";

    // Reembolsos (FR-227, FR-267).
    public const string ReembolsoSolicitado = "reembolso.solicitado";
    public const string ReembolsoConfirmado = "reembolso.confirmado";
    public const string ReembolsoFallido = "reembolso.fallido";

    // Derivación del expediente (FR-228 a FR-240).
    public const string ExpedienteVerificado = "expediente.verificado";
    public const string ExpedienteDerivado = "expediente.derivado";
    public const string ExpedienteDesvio = "expediente.desvio";
    public const string ExpedienteTomado = "expediente.tomado";
    public const string ExpedienteDevuelto = "expediente.devuelto";
    public const string ExpedienteEnviadoAAprobacion = "expediente.enviado_a_aprobacion";
    public const string ExpedienteObservado = "expediente.observado";
    public const string ExpedienteSubsanado = "expediente.subsanado";
    public const string ExpedienteResuelto = "expediente.resuelto";
    public const string ExpedienteNotificado = "expediente.notificado";
    public const string ExpedienteArchivado = "expediente.archivado";
    public const string ExpedienteArchivadoAutomatico = "expediente.archivado_automatico";
    public const string ExpedienteTransicionRechazada = "expediente.transicion_rechazada";
    public const string ExpedienteConflictoDeEstado = "expediente.conflicto_de_estado";
    public const string ExpedienteAccesoDenegadoPropio = "expediente.acceso_denegado_propio";

    // Firma, constancias, notificaciones y plazos (FR-244 a FR-251, FR-257).
    public const string FirmaRegistrada = "firma.registrada";
    public const string FirmaAlteracionDetectada = "firma.alteracion_detectada";
    public const string ConstanciaEmitida = "constancia.emitida";
    public const string NotificacionDepositada = "notificacion.depositada";
    public const string NotificacionLeida = "notificacion.leida";
    public const string NotificacionAvisoFallido = "notificacion.aviso_fallido";
    public const string PlazoRecalculado = "plazo.recalculado";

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

        // Módulo 2.
        TramiteCreado, TramiteEditado, TramiteActivado, TramiteDesactivado, TramiteSemillaCargada, TramiteAdvertenciaDni,
        HorarioActualizacionRechazada,
        ExpedientePresentado, ExpedientePresentacionRechazada, AdjuntoSubido, AdjuntoDescargado, AdjuntoRechazado,
        PagoIniciado, PagoAprobado, PagoRechazado, PagoPendiente, PagoRequiereRevision, PagoTardioRegistrado,
        PagoWebhookRechazado, PagoWebhookDiscrepancia, CredencialesPagoActualizadas,
        ReembolsoSolicitado, ReembolsoConfirmado, ReembolsoFallido,
        ExpedienteVerificado, ExpedienteDerivado, ExpedienteDesvio, ExpedienteTomado, ExpedienteDevuelto, ExpedienteEnviadoAAprobacion, ExpedienteObservado,
        ExpedienteSubsanado, ExpedienteResuelto, ExpedienteNotificado, ExpedienteArchivado, ExpedienteArchivadoAutomatico,
        ExpedienteTransicionRechazada, ExpedienteConflictoDeEstado, ExpedienteAccesoDenegadoPropio,
        FirmaRegistrada, FirmaAlteracionDetectada, ConstanciaEmitida,
        NotificacionDepositada, NotificacionLeida, NotificacionAvisoFallido, PlazoRecalculado,
    ];

    private static readonly HashSet<string> Conjunto = new(Todas, StringComparer.Ordinal);

    /// <summary>Indica si la acción pertenece al catálogo (comparación exacta: mayúsculas y espacios no se corrigen).</summary>
    public static bool EsValida(string? accion) => accion is not null && Conjunto.Contains(accion);
}
