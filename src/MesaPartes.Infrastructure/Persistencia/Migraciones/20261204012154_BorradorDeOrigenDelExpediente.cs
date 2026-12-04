using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class BorradorDeOrigenDelExpediente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "borrador_origen_id",
                table: "expedientes",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_expedientes_institucion_solicitante_borrador",
                table: "expedientes",
                columns: new[] { "institucion_id", "solicitante_id", "borrador_origen_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_expedientes_institucion_solicitante_borrador",
                table: "expedientes");

            migrationBuilder.DropColumn(
                name: "borrador_origen_id",
                table: "expedientes");
        }
    }
}
