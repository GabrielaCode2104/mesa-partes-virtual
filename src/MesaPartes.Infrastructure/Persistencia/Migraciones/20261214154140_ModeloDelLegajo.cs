using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <summary>
    /// T486 (enmienda 32, FR-309, FR-313): el adjunto admite el rol <c>interno</c> y la acción de ruta <c>atender</c> pasa a llamarse
    /// <c>revisar_visto_bueno</c>, con conversión de los datos. En <c>Down</c>, los adjuntos <c>interno</c> que existan impiden
    /// volver a la restricción anterior: no se borran ni se reclasifican.
    /// </summary>
    public partial class ModeloDelLegajo : Migration
    {
        /// <summary>SQL que cambia la acción en <c>pasos_ruta</c> y en el jsonb del trámite congelado, suspendiendo el FORCE de RLS.</summary>
        private static string CambiarAccion(string de, string a) => $"""
            ALTER TABLE pasos_ruta NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE expedientes NO FORCE ROW LEVEL SECURITY;
            UPDATE pasos_ruta SET accion = '{a}' WHERE accion = '{de}';
            UPDATE expedientes
               SET tramite_congelado = replace(tramite_congelado::text, '"accion": "{de}"', '"accion": "{a}"')::jsonb
             WHERE tramite_congelado::text LIKE '%"accion": "{de}"%';
            ALTER TABLE pasos_ruta FORCE ROW LEVEL SECURITY;
            ALTER TABLE expedientes FORCE ROW LEVEL SECURITY;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_pasos_ruta_accion",
                table: "pasos_ruta");

            migrationBuilder.DropCheckConstraint(
                name: "ck_adjuntos_rol",
                table: "adjuntos");

            // Datos: la acción «atender» pasa a «revisar_visto_bueno» en los pasos ya guardados y en el trámite congelado de cada
            // expediente (jsonb en camelCase, que PostgreSQL escribe con «": "»). Las dos tablas fuerzan RLS y esta migración
            // corre con el dueño de las tablas, así que se suspende el FORCE solo mientras se actualizan (dentro de la misma
            // transacción) y se vuelve a fijar.
            migrationBuilder.Sql(CambiarAccion("atender", "revisar_visto_bueno"));

            migrationBuilder.AddCheckConstraint(
                name: "ck_pasos_ruta_accion",
                table: "pasos_ruta",
                sql: "accion IN ('revisar_requisitos', 'revisar_visto_bueno', 'aprobar_firmar', 'notificar')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_adjuntos_rol",
                table: "adjuntos",
                sql: "rol IN ('requisito', 'subsanacion', 'respuesta', 'interno')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_pasos_ruta_accion",
                table: "pasos_ruta");

            migrationBuilder.DropCheckConstraint(
                name: "ck_adjuntos_rol",
                table: "adjuntos");

            migrationBuilder.Sql(CambiarAccion("revisar_visto_bueno", "atender"));

            migrationBuilder.AddCheckConstraint(
                name: "ck_pasos_ruta_accion",
                table: "pasos_ruta",
                sql: "accion IN ('revisar_requisitos', 'atender', 'aprobar_firmar', 'notificar')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_adjuntos_rol",
                table: "adjuntos",
                sql: "rol IN ('requisito', 'subsanacion', 'respuesta')");
        }
    }
}
