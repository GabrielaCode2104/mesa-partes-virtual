using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class TramitesDelTupa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "configuracion_tramites",
                columns: table => new
                {
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plazo_subsanacion_dias = table.Column<int>(type: "integer", nullable: false),
                    umbral_por_vencer_dias = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_configuracion_tramites", x => x.institucion_id);
                    table.CheckConstraint("ck_configuracion_tramites_subsanacion", "plazo_subsanacion_dias BETWEEN 1 AND 10");
                    table.CheckConstraint("ck_configuracion_tramites_umbral", "umbral_por_vencer_dias BETWEEN 0 AND 10");
                    table.ForeignKey(
                        name: "fk_configuracion_tramites_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tramites",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    costo = table.Column<decimal>(type: "numeric(10,2)", nullable: false),
                    plazo_dias_habiles = table.Column<int>(type: "integer", nullable: false),
                    area_id = table.Column<Guid>(type: "uuid", nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tramites", x => x.id);
                    table.CheckConstraint("ck_tramites_costo", "costo >= 0");
                    table.CheckConstraint("ck_tramites_plazo", "plazo_dias_habiles > 0");
                    table.CheckConstraint("ck_tramites_version", "version >= 1");
                    table.ForeignKey(
                        name: "fk_tramites_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pasos_ruta",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tramite_id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    area_id = table.Column<Guid>(type: "uuid", nullable: false),
                    accion = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pasos_ruta", x => x.id);
                    table.CheckConstraint("ck_pasos_ruta_accion", "accion IN ('revisar_requisitos', 'atender', 'aprobar_firmar', 'notificar')");
                    table.ForeignKey(
                        name: "fk_pasos_ruta_tramites_tramite_id",
                        column: x => x.tramite_id,
                        principalTable: "tramites",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "requisitos_tramite",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tramite_id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    texto = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    obligatorio = table.Column<bool>(type: "boolean", nullable: false),
                    modalidad = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    nombre_documento = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    condicion = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_requisitos_tramite", x => x.id);
                    table.CheckConstraint("ck_requisitos_condicion", "condicion IN ('siempre', 'representante_no_padre_madre')");
                    table.CheckConstraint("ck_requisitos_modalidad", "modalidad IN ('adjuntar', 'declarar')");
                    table.ForeignKey(
                        name: "fk_requisitos_tramite_tramites_tramite_id",
                        column: x => x.tramite_id,
                        principalTable: "tramites",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ux_pasos_ruta_tramite_orden",
                table: "pasos_ruta",
                columns: new[] { "tramite_id", "orden" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_requisitos_tramite_orden",
                table: "requisitos_tramite",
                columns: new[] { "tramite_id", "orden" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_tramites_institucion_activo",
                table: "tramites",
                columns: new[] { "institucion_id", "activo" });

            // Lo que EF no expresa (FR-203, RNF-18). El nombre es único por institución sin distinguir mayúsculas.
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_tramites_institucion_nombre ON tramites (institucion_id, lower(nombre));");

            // Claves foráneas compuestas con institucion_id: un trámite, un requisito o un paso nunca apuntan a un área ni a un
            // trámite de otra institución, aunque alguien escriba SQL directo.
            migrationBuilder.Sql("ALTER TABLE areas ADD CONSTRAINT uq_areas_institucion_id UNIQUE (institucion_id, id);");
            migrationBuilder.Sql("ALTER TABLE tramites ADD CONSTRAINT uq_tramites_institucion_id UNIQUE (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE tramites ADD CONSTRAINT fk_tramites_area_institucion " +
                "FOREIGN KEY (institucion_id, area_id) REFERENCES areas (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE pasos_ruta ADD CONSTRAINT fk_pasos_ruta_area_institucion " +
                "FOREIGN KEY (institucion_id, area_id) REFERENCES areas (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE requisitos_tramite ADD CONSTRAINT fk_requisitos_tramite_institucion " +
                "FOREIGN KEY (institucion_id, tramite_id) REFERENCES tramites (institucion_id, id) ON DELETE CASCADE;");
            migrationBuilder.Sql(
                "ALTER TABLE pasos_ruta ADD CONSTRAINT fk_pasos_ruta_tramite_institucion " +
                "FOREIGN KEY (institucion_id, tramite_id) REFERENCES tramites (institucion_id, id) ON DELETE CASCADE;");

            // Segunda capa de aislamiento: RLS habilitado y forzado con política de falla cerrada (principio II).
            migrationBuilder.HabilitarRlsDeTabla("tramites");
            migrationBuilder.HabilitarRlsDeTabla("requisitos_tramite");
            migrationBuilder.HabilitarRlsDeTabla("pasos_ruta");
            migrationBuilder.HabilitarRlsDeTabla("configuracion_tramites");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "configuracion_tramites");

            migrationBuilder.DropTable(
                name: "pasos_ruta");

            migrationBuilder.DropTable(
                name: "requisitos_tramite");

            migrationBuilder.DropTable(
                name: "tramites");

            migrationBuilder.Sql("ALTER TABLE areas DROP CONSTRAINT uq_areas_institucion_id;");
        }
    }
}
