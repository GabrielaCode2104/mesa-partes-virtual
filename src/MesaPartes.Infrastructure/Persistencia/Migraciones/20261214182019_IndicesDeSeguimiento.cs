using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class IndicesDeSeguimiento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_movimientos_institucion_id",
                table: "movimientos");

            migrationBuilder.CreateIndex(
                name: "ix_movimientos_institucion_actor",
                table: "movimientos",
                columns: new[] { "institucion_id", "actor_id", "expediente_id" });

            migrationBuilder.CreateIndex(
                name: "ix_movimientos_institucion_area_destino",
                table: "movimientos",
                columns: new[] { "institucion_id", "area_destino_id", "expediente_id" });

            migrationBuilder.CreateIndex(
                name: "ix_movimientos_institucion_area_origen",
                table: "movimientos",
                columns: new[] { "institucion_id", "area_origen_id", "expediente_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_movimientos_institucion_actor",
                table: "movimientos");

            migrationBuilder.DropIndex(
                name: "ix_movimientos_institucion_area_destino",
                table: "movimientos");

            migrationBuilder.DropIndex(
                name: "ix_movimientos_institucion_area_origen",
                table: "movimientos");

            migrationBuilder.CreateIndex(
                name: "ix_movimientos_institucion_id",
                table: "movimientos",
                column: "institucion_id");
        }
    }
}
