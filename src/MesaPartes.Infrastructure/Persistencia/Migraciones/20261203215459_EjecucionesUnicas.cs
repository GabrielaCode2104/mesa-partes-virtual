using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <summary>
    /// T386 (enmienda 10, FR-276, R-226): tabla <c>ejecuciones_unicas</c>, de solo inserción y con RLS forzada, donde cada
    /// institución registra las tareas que ya corrieron una vez (como el recálculo de plazos <c>plazos.dias_habiles_r223</c>).
    /// </summary>
    public partial class EjecucionesUnicas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ejecuciones_unicas",
                columns: table => new
                {
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    clave = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ejecutada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cantidad = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ejecuciones_unicas", x => new { x.institucion_id, x.clave });
                    table.CheckConstraint("ck_ejecuciones_unicas_cantidad", "cantidad >= 0");
                    table.ForeignKey(
                        name: "fk_ejecuciones_unicas_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            // Aislamiento por institución y solo inserción: el registro de que una tarea corrió no se modifica ni se borra.
            migrationBuilder.HabilitarRlsDeTablaDeSoloInsercion("ejecuciones_unicas");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ejecuciones_unicas");
        }
    }
}
