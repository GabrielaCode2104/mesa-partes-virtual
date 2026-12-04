using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class GestionDelExpediente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "area_destino_id",
                table: "movimientos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "area_origen_id",
                table: "movimientos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "estado_anterior",
                table: "movimientos",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "estado_nuevo",
                table: "movimientos",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "persona_destino_id",
                table: "movimientos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "dias_restantes_suspension",
                table: "expedientes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "plazo_suspendido",
                table: "expedientes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "observaciones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    expediente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    movimiento_id = table.Column<Guid>(type: "uuid", nullable: false),
                    motivo = table.Column<byte[]>(type: "bytea", nullable: false),
                    requisitos_observados = table.Column<string[]>(type: "text[]", nullable: false),
                    plazo_subsanacion_hasta = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    observada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    subsanada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_observaciones", x => x.id);
                    table.CheckConstraint("ck_observaciones_estado", "estado IN ('pendiente', 'subsanada')");
                    table.ForeignKey(
                        name: "fk_observaciones_expedientes_expediente_id",
                        column: x => x.expediente_id,
                        principalTable: "expedientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_observaciones_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_observaciones_movimientos_movimiento_id",
                        column: x => x.movimiento_id,
                        principalTable: "movimientos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "verificaciones_requisito",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    movimiento_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requisito_clave = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    conforme = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_verificaciones_requisito", x => x.id);
                    table.ForeignKey(
                        name: "fk_verificaciones_requisito_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_verificaciones_requisito_movimientos_movimiento_id",
                        column: x => x.movimiento_id,
                        principalTable: "movimientos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_movimientos_persona_destino_id",
                table: "movimientos",
                column: "persona_destino_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_movimientos_estado_anterior",
                table: "movimientos",
                sql: "estado_anterior IS NULL OR estado_anterior IN ('pendiente_pago', 'en_revision', 'observado', 'derivado', 'en_atencion', 'para_aprobacion', 'resuelto', 'notificado', 'archivado')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_movimientos_estado_nuevo",
                table: "movimientos",
                sql: "estado_nuevo IS NULL OR estado_nuevo IN ('pendiente_pago', 'en_revision', 'observado', 'derivado', 'en_atencion', 'para_aprobacion', 'resuelto', 'notificado', 'archivado')");

            migrationBuilder.CreateIndex(
                name: "ix_expedientes_bandeja_estado_area_vence",
                table: "expedientes",
                columns: new[] { "institucion_id", "estado", "area_actual_id", "vence_en" });

            migrationBuilder.CreateIndex(
                name: "ix_expedientes_bandeja_estado_por_vencer",
                table: "expedientes",
                columns: new[] { "institucion_id", "estado", "por_vencer_desde" });

            migrationBuilder.CreateIndex(
                name: "ix_observaciones_expediente_id",
                table: "observaciones",
                column: "expediente_id");

            migrationBuilder.CreateIndex(
                name: "ix_observaciones_movimiento_id",
                table: "observaciones",
                column: "movimiento_id");

            migrationBuilder.CreateIndex(
                name: "ux_observaciones_pendiente_por_expediente",
                table: "observaciones",
                columns: new[] { "institucion_id", "expediente_id" },
                unique: true,
                filter: "estado = 'pendiente'");

            migrationBuilder.CreateIndex(
                name: "ix_verificaciones_requisito_institucion_id",
                table: "verificaciones_requisito",
                column: "institucion_id");

            migrationBuilder.CreateIndex(
                name: "ux_verificaciones_requisito_movimiento_clave",
                table: "verificaciones_requisito",
                columns: new[] { "movimiento_id", "requisito_clave" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_movimientos_usuarios_persona_destino_id",
                table: "movimientos",
                column: "persona_destino_id",
                principalTable: "usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // Claves foráneas compuestas con institucion_id (RNF-18): ninguna fila de la gestión apunta a un expediente, un
            // movimiento o un área de otra institución, aunque alguien escriba SQL directo.
            migrationBuilder.Sql("ALTER TABLE movimientos ADD CONSTRAINT uq_movimientos_institucion_id UNIQUE (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE movimientos ADD CONSTRAINT fk_movimientos_area_origen_institucion " +
                "FOREIGN KEY (institucion_id, area_origen_id) REFERENCES areas (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE movimientos ADD CONSTRAINT fk_movimientos_area_destino_institucion " +
                "FOREIGN KEY (institucion_id, area_destino_id) REFERENCES areas (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE verificaciones_requisito ADD CONSTRAINT fk_verificaciones_requisito_movimiento_institucion " +
                "FOREIGN KEY (institucion_id, movimiento_id) REFERENCES movimientos (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE observaciones ADD CONSTRAINT fk_observaciones_expediente_institucion " +
                "FOREIGN KEY (institucion_id, expediente_id) REFERENCES expedientes (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE observaciones ADD CONSTRAINT fk_observaciones_movimiento_institucion " +
                "FOREIGN KEY (institucion_id, movimiento_id) REFERENCES movimientos (institucion_id, id);");

            // RLS forzada (principio II): la observación cambia a subsanada, así que ninguna de las dos es de solo inserción.
            migrationBuilder.HabilitarRlsDeTabla("verificaciones_requisito");
            migrationBuilder.HabilitarRlsDeTabla("observaciones");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE movimientos DROP CONSTRAINT fk_movimientos_area_origen_institucion;");
            migrationBuilder.Sql("ALTER TABLE movimientos DROP CONSTRAINT fk_movimientos_area_destino_institucion;");

            migrationBuilder.DropForeignKey(
                name: "fk_movimientos_usuarios_persona_destino_id",
                table: "movimientos");

            migrationBuilder.DropTable(
                name: "observaciones");

            migrationBuilder.DropTable(
                name: "verificaciones_requisito");

            migrationBuilder.Sql("ALTER TABLE movimientos DROP CONSTRAINT uq_movimientos_institucion_id;");

            migrationBuilder.DropIndex(
                name: "ix_movimientos_persona_destino_id",
                table: "movimientos");

            migrationBuilder.DropCheckConstraint(
                name: "ck_movimientos_estado_anterior",
                table: "movimientos");

            migrationBuilder.DropCheckConstraint(
                name: "ck_movimientos_estado_nuevo",
                table: "movimientos");

            migrationBuilder.DropIndex(
                name: "ix_expedientes_bandeja_estado_area_vence",
                table: "expedientes");

            migrationBuilder.DropIndex(
                name: "ix_expedientes_bandeja_estado_por_vencer",
                table: "expedientes");

            migrationBuilder.DropColumn(
                name: "area_destino_id",
                table: "movimientos");

            migrationBuilder.DropColumn(
                name: "area_origen_id",
                table: "movimientos");

            migrationBuilder.DropColumn(
                name: "estado_anterior",
                table: "movimientos");

            migrationBuilder.DropColumn(
                name: "estado_nuevo",
                table: "movimientos");

            migrationBuilder.DropColumn(
                name: "persona_destino_id",
                table: "movimientos");

            migrationBuilder.DropColumn(
                name: "dias_restantes_suspension",
                table: "expedientes");

            migrationBuilder.DropColumn(
                name: "plazo_suspendido",
                table: "expedientes");
        }
    }
}
