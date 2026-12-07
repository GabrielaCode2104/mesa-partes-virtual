using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class AvisosDeLaRespuesta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notificaciones_casilla_aviso_correo",
                table: "notificaciones_casilla");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notificaciones_casilla_aviso_sms",
                table: "notificaciones_casilla");

            migrationBuilder.DropColumn(
                name: "aviso_correo",
                table: "notificaciones_casilla");

            migrationBuilder.DropColumn(
                name: "aviso_sms",
                table: "notificaciones_casilla");

            migrationBuilder.AddColumn<Guid>(
                name: "mensaje_correo_id",
                table: "notificaciones_casilla",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "mensaje_sms_id",
                table: "notificaciones_casilla",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_notificaciones_casilla_mensaje_correo_id",
                table: "notificaciones_casilla",
                column: "mensaje_correo_id");

            migrationBuilder.CreateIndex(
                name: "ix_notificaciones_casilla_mensaje_sms_id",
                table: "notificaciones_casilla",
                column: "mensaje_sms_id");

            migrationBuilder.CreateIndex(
                name: "ux_notificaciones_casilla_respuesta",
                table: "notificaciones_casilla",
                columns: new[] { "institucion_id", "expediente_id" },
                unique: true,
                filter: "tipo = 'respuesta'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notificaciones_casilla_adjunto",
                table: "notificaciones_casilla",
                sql: "(tipo = 'respuesta') = (adjunto_id IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "fk_notificaciones_casilla_mensajes_salientes_mensaje_correo_id",
                table: "notificaciones_casilla",
                column: "mensaje_correo_id",
                principalTable: "mensajes_salientes",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_notificaciones_casilla_mensajes_salientes_mensaje_sms_id",
                table: "notificaciones_casilla",
                column: "mensaje_sms_id",
                principalTable: "mensajes_salientes",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // T444 (RNF-18): los avisos son mensajes de la misma institución y el documento es del mismo expediente, con claves
            // foráneas compuestas como las de T407 y T303.
            migrationBuilder.Sql("ALTER TABLE mensajes_salientes ADD CONSTRAINT uq_mensajes_salientes_institucion_id UNIQUE (institucion_id, id);");
            migrationBuilder.Sql("ALTER TABLE adjuntos ADD CONSTRAINT uq_adjuntos_institucion_expediente_id UNIQUE (institucion_id, expediente_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE notificaciones_casilla ADD CONSTRAINT fk_notificaciones_casilla_mensaje_correo_institucion " +
                "FOREIGN KEY (institucion_id, mensaje_correo_id) REFERENCES mensajes_salientes (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE notificaciones_casilla ADD CONSTRAINT fk_notificaciones_casilla_mensaje_sms_institucion " +
                "FOREIGN KEY (institucion_id, mensaje_sms_id) REFERENCES mensajes_salientes (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE notificaciones_casilla ADD CONSTRAINT fk_notificaciones_casilla_documento_del_expediente " +
                "FOREIGN KEY (institucion_id, expediente_id, adjunto_id) REFERENCES adjuntos (institucion_id, expediente_id, id);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE notificaciones_casilla DROP CONSTRAINT fk_notificaciones_casilla_documento_del_expediente;");
            migrationBuilder.Sql("ALTER TABLE notificaciones_casilla DROP CONSTRAINT fk_notificaciones_casilla_mensaje_sms_institucion;");
            migrationBuilder.Sql("ALTER TABLE notificaciones_casilla DROP CONSTRAINT fk_notificaciones_casilla_mensaje_correo_institucion;");
            migrationBuilder.Sql("ALTER TABLE adjuntos DROP CONSTRAINT uq_adjuntos_institucion_expediente_id;");
            migrationBuilder.Sql("ALTER TABLE mensajes_salientes DROP CONSTRAINT uq_mensajes_salientes_institucion_id;");

            migrationBuilder.DropForeignKey(
                name: "fk_notificaciones_casilla_mensajes_salientes_mensaje_correo_id",
                table: "notificaciones_casilla");

            migrationBuilder.DropForeignKey(
                name: "fk_notificaciones_casilla_mensajes_salientes_mensaje_sms_id",
                table: "notificaciones_casilla");

            migrationBuilder.DropIndex(
                name: "ix_notificaciones_casilla_mensaje_correo_id",
                table: "notificaciones_casilla");

            migrationBuilder.DropIndex(
                name: "ix_notificaciones_casilla_mensaje_sms_id",
                table: "notificaciones_casilla");

            migrationBuilder.DropIndex(
                name: "ux_notificaciones_casilla_respuesta",
                table: "notificaciones_casilla");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notificaciones_casilla_adjunto",
                table: "notificaciones_casilla");

            migrationBuilder.DropColumn(
                name: "mensaje_correo_id",
                table: "notificaciones_casilla");

            migrationBuilder.DropColumn(
                name: "mensaje_sms_id",
                table: "notificaciones_casilla");

            migrationBuilder.AddColumn<string>(
                name: "aviso_correo",
                table: "notificaciones_casilla",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "pendiente");

            migrationBuilder.AddColumn<string>(
                name: "aviso_sms",
                table: "notificaciones_casilla",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "pendiente");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notificaciones_casilla_aviso_correo",
                table: "notificaciones_casilla",
                sql: "aviso_correo IN ('pendiente', 'enviado', 'fallido')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notificaciones_casilla_aviso_sms",
                table: "notificaciones_casilla",
                sql: "aviso_sms IN ('pendiente', 'enviado', 'fallido')");
        }
    }
}
