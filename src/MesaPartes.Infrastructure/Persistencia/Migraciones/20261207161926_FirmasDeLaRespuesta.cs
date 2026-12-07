using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FirmasDeLaRespuesta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "firmas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    expediente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    adjunto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    firmante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    resultado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    motivo_cifrado = table.Column<byte[]>(type: "bytea", nullable: true),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    firmado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    adjunto_rol = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "respuesta")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_firmas", x => x.id);
                    table.CheckConstraint("ck_firmas_adjunto_rol", "adjunto_rol = 'respuesta'");
                    table.CheckConstraint("ck_firmas_motivo", "(resultado = 'denegado') = (motivo_cifrado IS NOT NULL)");
                    table.CheckConstraint("ck_firmas_resultado", "resultado IN ('aprobado', 'denegado')");
                    table.CheckConstraint("ck_firmas_sha256", "sha256 ~ '^[0-9a-f]{64}$'");
                    table.ForeignKey(
                        name: "fk_firmas_adjuntos_adjunto_id",
                        column: x => x.adjunto_id,
                        principalTable: "adjuntos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_firmas_expedientes_expediente_id",
                        column: x => x.expediente_id,
                        principalTable: "expedientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_firmas_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_firmas_usuarios_firmante_id",
                        column: x => x.firmante_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_firmas_adjunto_id",
                table: "firmas",
                column: "adjunto_id");

            migrationBuilder.CreateIndex(
                name: "ix_firmas_expediente_firmado",
                table: "firmas",
                columns: new[] { "institucion_id", "expediente_id", "firmado_en" });

            migrationBuilder.CreateIndex(
                name: "ix_firmas_expediente_id",
                table: "firmas",
                column: "expediente_id");

            migrationBuilder.CreateIndex(
                name: "ix_firmas_firmante_id",
                table: "firmas",
                column: "firmante_id");

            // Claves foráneas compuestas con institucion_id (RNF-18): una firma nunca apunta al expediente de otra institución, y
            // solo apunta a un adjunto de respuesta de su propio expediente (data-model.md: «una restricción impide firmar un
            // adjunto cuyo rol no sea respuesta»), aunque alguien escriba SQL directo. adjunto_rol vale siempre 'respuesta'.
            migrationBuilder.Sql(
                "ALTER TABLE adjuntos ADD CONSTRAINT uq_adjuntos_institucion_expediente_id_rol UNIQUE (institucion_id, expediente_id, id, rol);");
            migrationBuilder.Sql(
                "ALTER TABLE firmas ADD CONSTRAINT fk_firmas_expediente_institucion " +
                "FOREIGN KEY (institucion_id, expediente_id) REFERENCES expedientes (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE firmas ADD CONSTRAINT fk_firmas_documento_de_respuesta " +
                "FOREIGN KEY (institucion_id, expediente_id, adjunto_id, adjunto_rol) " +
                "REFERENCES adjuntos (institucion_id, expediente_id, id, rol);");

            // RLS forzada (principio II) y solo inserción: devolver para corregir agrega otra firma, nunca cambia la anterior.
            migrationBuilder.HabilitarRlsDeTablaDeSoloInsercion("firmas");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "firmas");

            migrationBuilder.Sql("ALTER TABLE adjuntos DROP CONSTRAINT uq_adjuntos_institucion_expediente_id_rol;");
        }
    }
}
