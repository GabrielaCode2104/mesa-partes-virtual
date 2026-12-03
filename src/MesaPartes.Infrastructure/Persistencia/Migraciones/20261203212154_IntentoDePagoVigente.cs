using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <summary>
    /// T362 (enmienda 9): <c>pagos.url_de_pago</c> (FR-277, para devolver el mismo intento mientras su orden siga vigente) y
    /// <c>pagos.estado_cambiado_en</c> (FR-284, historial de intentos). Los pagos ya guardados quedan sin dirección, así que
    /// ninguno se reutiliza, y toman como último cambio su aprobación o, si no la tienen, su creación.
    /// </summary>
    public partial class IntentoDePagoVigente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "estado_cambiado_en",
                table: "pagos",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<string>(
                name: "url_de_pago",
                table: "pagos",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.Sql("UPDATE pagos SET estado_cambiado_en = COALESCE(aprobado_en, creado_en);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "estado_cambiado_en",
                table: "pagos");

            migrationBuilder.DropColumn(
                name: "url_de_pago",
                table: "pagos");
        }
    }
}
