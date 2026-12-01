using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Auditoria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "auditoria",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    ocurrio_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_rol = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    accion = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    entidad_tipo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    entidad_id = table.Column<Guid>(type: "uuid", nullable: true),
                    resultado = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    huella_origen = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    correlacion_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_auditoria", x => x.id);
                    table.CheckConstraint("ck_auditoria_accion", "accion IN ('institucion.registrada', 'institucion.editada', 'institucion.desactivada', 'institucion.reactivada', 'usuario.registrado', 'usuario.casilla_activada', 'usuario.aceptaciones_registradas', 'sesion.iniciada', 'sesion.fallida', 'sesion.bloqueo', 'sesion.cerrada', 'sesion.revocada', 'contrasena.cambiada', 'contrasena.restablecida', 'segundo_factor.activado', 'segundo_factor.desactivado', 'segundo_factor.codigo_recuperacion_usado', 'personal.invitacion_activada', 'personal.invitacion_rechazada', 'segundo_factor.restablecido_por_administrador', 'segundo_factor.restablecido_por_superadministrador', 'administrado.busqueda_para_restablecimiento', 'personal.alta', 'personal.modificado', 'personal.baja', 'personal.rol_cambiado', 'area.creada', 'area.editada', 'area.desactivada', 'horario.actualizado', 'dia_inhabil.creado', 'dia_inhabil.editado', 'dia_inhabil.eliminado')");
                    table.CheckConstraint("ck_auditoria_resultado", "resultado IN ('exito', 'fallo')");
                    table.ForeignKey(
                        name: "fk_auditoria_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_auditoria_usuarios_actor_usuario_id",
                        column: x => x.actor_usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_auditoria_actor_usuario_id",
                table: "auditoria",
                column: "actor_usuario_id");

            migrationBuilder.CreateIndex(
                name: "ix_auditoria_entidad",
                table: "auditoria",
                columns: new[] { "entidad_tipo", "entidad_id" });

            migrationBuilder.CreateIndex(
                name: "ix_auditoria_institucion_fecha",
                table: "auditoria",
                columns: new[] { "institucion_id", "ocurrio_en" });

            // T049 (FR-036, R-12). Escrito a mano: RLS de institución opcional (nula = plataforma), solo inserción para la
            // API y vista de plataforma.
            migrationBuilder.HabilitarRlsInstitucionOpcional("auditoria");

            // Historial de solo inserción: la API conserva SELECT e INSERT; no puede modificar ni borrar eventos.
            migrationBuilder.Sql("REVOKE UPDATE, DELETE, TRUNCATE ON TABLE auditoria FROM PUBLIC, mpv_app, mpv_hangfire;");

            // La plataforma lee directamente solo sus propios eventos (institución nula). Para los eventos de institución usa
            // la vista, que pertenece al migrador: una política de solo lectura le deja ver todas las filas y la vista aplica
            // el filtro del contexto «plataforma». Las demás conexiones no ven nada por la vista.
            migrationBuilder.Sql(
                """
                CREATE POLICY lectura_para_la_vista_de_plataforma ON auditoria FOR SELECT TO mpv_migrador USING (true);
                """);
            migrationBuilder.Sql(
                """
                CREATE VIEW auditoria_plataforma AS
                SELECT id, institucion_id, ocurrio_en, actor_usuario_id, actor_rol, accion, entidad_tipo, entidad_id,
                       resultado, motivo, huella_origen, correlacion_id
                FROM auditoria
                WHERE current_setting('app.contexto', true) = 'plataforma';
                """);
            migrationBuilder.Sql("REVOKE ALL ON TABLE auditoria_plataforma FROM PUBLIC, mpv_hangfire, mpv_cifrado;");
            migrationBuilder.Sql("REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON TABLE auditoria_plataforma FROM mpv_app;");
            migrationBuilder.Sql("GRANT SELECT ON TABLE auditoria_plataforma TO mpv_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS auditoria_plataforma;");
            migrationBuilder.Sql("DROP POLICY IF EXISTS lectura_para_la_vista_de_plataforma ON auditoria;");
            migrationBuilder.DropTable(
                name: "auditoria");
        }
    }
}
