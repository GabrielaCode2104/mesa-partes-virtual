using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <summary>
    /// Enmienda 19 (T399, FR-292): la observación guarda los documentos enviados con la subsanación y el movimiento <c>subsanado</c>.
    /// Las observaciones ya subsanadas quedan con la lista vacía; la vista del personal toma para ellas los documentos corregidos que
    /// se subieron mientras estuvieron abiertas.
    /// </summary>
    public partial class SubsanacionPorRequisito : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid[]>(
                name: "adjuntos_subsanacion",
                table: "observaciones",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "'{}'::uuid[]");

            migrationBuilder.AddColumn<Guid>(
                name: "movimiento_subsanado_id",
                table: "observaciones",
                type: "uuid",
                nullable: true);

            // El valor por defecto solo sirve para las filas existentes: la aplicación siempre escribe la lista.
            migrationBuilder.Sql("ALTER TABLE observaciones ALTER COLUMN adjuntos_subsanacion DROP DEFAULT;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "adjuntos_subsanacion",
                table: "observaciones");

            migrationBuilder.DropColumn(
                name: "movimiento_subsanado_id",
                table: "observaciones");
        }
    }
}
