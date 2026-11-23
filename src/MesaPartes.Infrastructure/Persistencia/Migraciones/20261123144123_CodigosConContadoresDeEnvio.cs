using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CodigosConContadoresDeEnvio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "creado_en",
                table: "codigos_verificacion",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<string>(
                name: "destino_idx",
                table: "codigos_verificacion",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_codigos_verificacion_destino",
                table: "codigos_verificacion",
                columns: new[] { "canal", "destino_idx", "creado_en" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_codigos_verificacion_destino",
                table: "codigos_verificacion");

            migrationBuilder.DropColumn(
                name: "creado_en",
                table: "codigos_verificacion");

            migrationBuilder.DropColumn(
                name: "destino_idx",
                table: "codigos_verificacion");
        }
    }
}
