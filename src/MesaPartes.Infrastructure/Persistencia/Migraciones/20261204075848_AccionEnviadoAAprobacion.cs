using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class AccionEnviadoAAprobacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_auditoria_accion",
                table: "auditoria");

            migrationBuilder.AddCheckConstraint(
                name: "ck_auditoria_accion",
                table: "auditoria",
                sql: "accion IN ('institucion.registrada', 'institucion.editada', 'institucion.desactivada', 'institucion.reactivada', 'usuario.registrado', 'usuario.casilla_activada', 'usuario.aceptaciones_registradas', 'usuario.registro_rechazado_por_dni', 'usuario.registro_rechazado_por_correo', 'sesion.iniciada', 'sesion.fallida', 'sesion.bloqueo', 'sesion.cerrada', 'sesion.revocada', 'contrasena.cambiada', 'contrasena.restablecida', 'segundo_factor.activado', 'segundo_factor.desactivado', 'segundo_factor.codigo_recuperacion_usado', 'personal.invitacion_activada', 'personal.invitacion_rechazada', 'segundo_factor.restablecido_por_administrador', 'segundo_factor.restablecido_por_superadministrador', 'administrado.busqueda_para_restablecimiento', 'personal.alta', 'personal.modificado', 'personal.baja', 'personal.rol_cambiado', 'area.creada', 'area.editada', 'area.desactivada', 'horario.actualizado', 'dia_inhabil.creado', 'dia_inhabil.editado', 'dia_inhabil.eliminado', 'tramite.creado', 'tramite.editado', 'tramite.activado', 'tramite.desactivado', 'tramite.semilla_cargada', 'tramite.advertencia_dni', 'horario.actualizacion_rechazada', 'expediente.presentado', 'expediente.presentacion_rechazada', 'adjunto.subido', 'adjunto.descargado', 'adjunto.rechazado', 'pago.iniciado', 'pago.aprobado', 'pago.rechazado', 'pago.pendiente', 'pago.requiere_revision', 'pago.tardio_registrado', 'pago.webhook_rechazado', 'pago.webhook_discrepancia', 'credenciales_pago.actualizadas', 'reembolso.solicitado', 'reembolso.confirmado', 'reembolso.fallido', 'expediente.verificado', 'expediente.derivado', 'expediente.desvio', 'expediente.tomado', 'expediente.devuelto', 'expediente.enviado_a_aprobacion', 'expediente.observado', 'expediente.subsanado', 'expediente.resuelto', 'expediente.notificado', 'expediente.archivado', 'expediente.archivado_automatico', 'expediente.transicion_rechazada', 'expediente.conflicto_de_estado', 'expediente.acceso_denegado_propio', 'firma.registrada', 'firma.alteracion_detectada', 'constancia.emitida', 'notificacion.depositada', 'notificacion.leida', 'notificacion.aviso_fallido', 'plazo.recalculado')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_auditoria_accion",
                table: "auditoria");

            migrationBuilder.AddCheckConstraint(
                name: "ck_auditoria_accion",
                table: "auditoria",
                sql: "accion IN ('institucion.registrada', 'institucion.editada', 'institucion.desactivada', 'institucion.reactivada', 'usuario.registrado', 'usuario.casilla_activada', 'usuario.aceptaciones_registradas', 'usuario.registro_rechazado_por_dni', 'usuario.registro_rechazado_por_correo', 'sesion.iniciada', 'sesion.fallida', 'sesion.bloqueo', 'sesion.cerrada', 'sesion.revocada', 'contrasena.cambiada', 'contrasena.restablecida', 'segundo_factor.activado', 'segundo_factor.desactivado', 'segundo_factor.codigo_recuperacion_usado', 'personal.invitacion_activada', 'personal.invitacion_rechazada', 'segundo_factor.restablecido_por_administrador', 'segundo_factor.restablecido_por_superadministrador', 'administrado.busqueda_para_restablecimiento', 'personal.alta', 'personal.modificado', 'personal.baja', 'personal.rol_cambiado', 'area.creada', 'area.editada', 'area.desactivada', 'horario.actualizado', 'dia_inhabil.creado', 'dia_inhabil.editado', 'dia_inhabil.eliminado', 'tramite.creado', 'tramite.editado', 'tramite.activado', 'tramite.desactivado', 'tramite.semilla_cargada', 'tramite.advertencia_dni', 'horario.actualizacion_rechazada', 'expediente.presentado', 'expediente.presentacion_rechazada', 'adjunto.subido', 'adjunto.descargado', 'adjunto.rechazado', 'pago.iniciado', 'pago.aprobado', 'pago.rechazado', 'pago.pendiente', 'pago.requiere_revision', 'pago.tardio_registrado', 'pago.webhook_rechazado', 'pago.webhook_discrepancia', 'credenciales_pago.actualizadas', 'reembolso.solicitado', 'reembolso.confirmado', 'reembolso.fallido', 'expediente.verificado', 'expediente.derivado', 'expediente.desvio', 'expediente.tomado', 'expediente.devuelto', 'expediente.observado', 'expediente.subsanado', 'expediente.resuelto', 'expediente.notificado', 'expediente.archivado', 'expediente.archivado_automatico', 'expediente.transicion_rechazada', 'expediente.conflicto_de_estado', 'expediente.acceso_denegado_propio', 'firma.registrada', 'firma.alteracion_detectada', 'constancia.emitida', 'notificacion.depositada', 'notificacion.leida', 'notificacion.aviso_fallido', 'plazo.recalculado')");
        }
    }
}
