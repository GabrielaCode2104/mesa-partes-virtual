using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class NotificacionesDeCasilla : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "notificaciones_casilla",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    expediente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    casilla_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    titulo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    adjunto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    observacion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    depositada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    surte_efecto_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    primera_lectura_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    plazo_confirmacion_hasta = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    aviso_correo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    aviso_sms = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notificaciones_casilla", x => x.id);
                    table.CheckConstraint("ck_notificaciones_casilla_aviso_correo", "aviso_correo IN ('pendiente', 'enviado', 'fallido')");
                    table.CheckConstraint("ck_notificaciones_casilla_aviso_sms", "aviso_sms IN ('pendiente', 'enviado', 'fallido')");
                    table.CheckConstraint("ck_notificaciones_casilla_efecto", "surte_efecto_en >= depositada_en");
                    table.CheckConstraint("ck_notificaciones_casilla_observacion", "(tipo = 'observacion') = (observacion_id IS NOT NULL)");
                    table.CheckConstraint("ck_notificaciones_casilla_tipo", "tipo IN ('respuesta', 'aviso', 'observacion')");
                    table.ForeignKey(
                        name: "fk_notificaciones_casilla_adjuntos_adjunto_id",
                        column: x => x.adjunto_id,
                        principalTable: "adjuntos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_notificaciones_casilla_casillas_casilla_id",
                        column: x => x.casilla_id,
                        principalTable: "casillas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_notificaciones_casilla_expedientes_expediente_id",
                        column: x => x.expediente_id,
                        principalTable: "expedientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_notificaciones_casilla_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_notificaciones_casilla_observaciones_observacion_id",
                        column: x => x.observacion_id,
                        principalTable: "observaciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_notificaciones_casilla_adjunto_id",
                table: "notificaciones_casilla",
                column: "adjunto_id");

            migrationBuilder.CreateIndex(
                name: "ix_notificaciones_casilla_casilla_depositada",
                table: "notificaciones_casilla",
                columns: new[] { "institucion_id", "casilla_id", "depositada_en" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "ix_notificaciones_casilla_casilla_id",
                table: "notificaciones_casilla",
                column: "casilla_id");

            migrationBuilder.CreateIndex(
                name: "ix_notificaciones_casilla_expediente",
                table: "notificaciones_casilla",
                column: "expediente_id");

            migrationBuilder.CreateIndex(
                name: "ux_notificaciones_casilla_observacion",
                table: "notificaciones_casilla",
                column: "observacion_id",
                unique: true,
                filter: "observacion_id IS NOT NULL");

            // Claves foráneas compuestas con institucion_id (RNF-18, enmienda 20): ninguna notificación apunta a la casilla, el
            // expediente o la observación de otra institución, aunque alguien escriba SQL directo.
            migrationBuilder.Sql("ALTER TABLE casillas ADD CONSTRAINT uq_casillas_institucion_id UNIQUE (institucion_id, id);");
            migrationBuilder.Sql("ALTER TABLE observaciones ADD CONSTRAINT uq_observaciones_institucion_id UNIQUE (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE notificaciones_casilla ADD CONSTRAINT fk_notificaciones_casilla_casilla_institucion " +
                "FOREIGN KEY (institucion_id, casilla_id) REFERENCES casillas (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE notificaciones_casilla ADD CONSTRAINT fk_notificaciones_casilla_expediente_institucion " +
                "FOREIGN KEY (institucion_id, expediente_id) REFERENCES expedientes (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE notificaciones_casilla ADD CONSTRAINT fk_notificaciones_casilla_observacion_institucion " +
                "FOREIGN KEY (institucion_id, observacion_id) REFERENCES observaciones (institucion_id, id);");

            // RLS forzada (principio II): la primera lectura se guarda al abrirla, así que no es de solo inserción.
            migrationBuilder.HabilitarRlsDeTabla("notificaciones_casilla");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "notificaciones_casilla");

            migrationBuilder.Sql("ALTER TABLE observaciones DROP CONSTRAINT uq_observaciones_institucion_id;");
            migrationBuilder.Sql("ALTER TABLE casillas DROP CONSTRAINT uq_casillas_institucion_id;");
        }
    }
}
