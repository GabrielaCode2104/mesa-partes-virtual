using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FirmaEtiquetada : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "area_nombre",
                table: "firmas",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "codigo_de_verificacion",
                table: "firmas",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "firmante_cargo",
                table: "firmas",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "firmante_nombre",
                table: "firmas",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "area_nombre",
                table: "firmas");

            migrationBuilder.DropColumn(
                name: "codigo_de_verificacion",
                table: "firmas");

            migrationBuilder.DropColumn(
                name: "firmante_cargo",
                table: "firmas");

            migrationBuilder.DropColumn(
                name: "firmante_nombre",
                table: "firmas");
        }
    }
}
