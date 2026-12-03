using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <summary>
    /// T385 (enmienda 10, FR-277): un solo intento pendiente con orden por expediente. Si una carrera anterior dejó dos, solo el
    /// más reciente conserva su dirección de pago. Los demás siguen pendientes, por si llega una aprobación tardía, pero dejan
    /// de reutilizarse.
    /// </summary>
    public partial class IntentoPendienteUnico : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE pagos SET url_de_pago = NULL
                WHERE estado = 'pendiente' AND url_de_pago IS NOT NULL
                  AND id NOT IN (
                    SELECT DISTINCT ON (institucion_id, expediente_id) id
                    FROM pagos
                    WHERE estado = 'pendiente' AND url_de_pago IS NOT NULL
                    ORDER BY institucion_id, expediente_id, creado_en DESC, id DESC);
                """);

            migrationBuilder.CreateIndex(
                name: "ux_pagos_pendiente_con_orden",
                table: "pagos",
                columns: new[] { "institucion_id", "expediente_id" },
                unique: true,
                filter: "estado = 'pendiente' AND url_de_pago IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_pagos_pendiente_con_orden",
                table: "pagos");
        }
    }
}
