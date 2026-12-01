using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ConfiguracionInstitucional : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "areas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    activa = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_areas", x => x.id);
                    table.ForeignKey(
                        name: "fk_areas_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dias_inhabiles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    motivo = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dias_inhabiles", x => x.id);
                    table.ForeignKey(
                        name: "fk_dias_inhabiles_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "horarios_tramos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dia_semana = table.Column<int>(type: "integer", nullable: false),
                    hora_apertura = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    hora_cierre = table.Column<TimeOnly>(type: "time without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_horarios_tramos", x => x.id);
                    table.CheckConstraint("ck_horarios_tramos_cierre_posterior", "hora_cierre > hora_apertura");
                    table.CheckConstraint("ck_horarios_tramos_dia", "dia_semana BETWEEN 1 AND 7");
                    table.ForeignKey(
                        name: "fk_horarios_tramos_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "perfiles_personal",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rol = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    area_id = table.Column<Guid>(type: "uuid", nullable: true),
                    estado = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_perfiles_personal", x => x.id);
                    table.CheckConstraint("ck_perfiles_personal_area_responsable", "rol <> 'responsable_area' OR area_id IS NOT NULL");
                    table.CheckConstraint("ck_perfiles_personal_estado", "estado IN ('invitado', 'activo', 'de_baja')");
                    table.CheckConstraint("ck_perfiles_personal_rol", "rol IN ('mesa_partes', 'responsable_area', 'director', 'administrador_institucion')");
                    table.ForeignKey(
                        name: "fk_perfiles_personal_areas_area_id",
                        column: x => x.area_id,
                        principalTable: "areas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_perfiles_personal_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_perfiles_personal_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_areas_institucion",
                table: "areas",
                column: "institucion_id");

            migrationBuilder.CreateIndex(
                name: "ux_dias_inhabiles_institucion_fecha",
                table: "dias_inhabiles",
                columns: new[] { "institucion_id", "fecha" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_horarios_tramos_institucion_dia",
                table: "horarios_tramos",
                columns: new[] { "institucion_id", "dia_semana" });

            migrationBuilder.CreateIndex(
                name: "ix_perfiles_personal_area_id",
                table: "perfiles_personal",
                column: "area_id");

            migrationBuilder.CreateIndex(
                name: "ix_perfiles_personal_institucion",
                table: "perfiles_personal",
                column: "institucion_id");

            migrationBuilder.CreateIndex(
                name: "ux_perfiles_personal_usuario",
                table: "perfiles_personal",
                column: "usuario_id",
                unique: true);

            // T122 (data-model.md «areas»): el nombre del área es único por institución sin distinguir mayúsculas. EF no declara
            // índices de expresión, así que se crea aquí con SQL.
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_areas_institucion_nombre ON areas (institucion_id, lower(nombre));");

            // Aislamiento por institución (principio II, FR-033): RLS forzada con la política común.
            migrationBuilder.HabilitarRls("areas");
            migrationBuilder.HabilitarRls("perfiles_personal");
            migrationBuilder.HabilitarRls("horarios_tramos");
            migrationBuilder.HabilitarRls("dias_inhabiles");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dias_inhabiles");

            migrationBuilder.DropTable(
                name: "horarios_tramos");

            migrationBuilder.DropTable(
                name: "perfiles_personal");

            migrationBuilder.DropTable(
                name: "areas");
        }
    }
}
