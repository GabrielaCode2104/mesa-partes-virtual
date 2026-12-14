using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class SubdominioCorreoReservado : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_instituciones_subdominio_no_reservado",
                table: "instituciones");

            migrationBuilder.AddCheckConstraint(
                name: "ck_instituciones_subdominio_no_reservado",
                table: "instituciones",
                sql: "subdominio NOT IN ('admin', 'api', 'app', 'correo', 'mail', 'static', 'status', 'www')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_instituciones_subdominio_no_reservado",
                table: "instituciones");

            migrationBuilder.AddCheckConstraint(
                name: "ck_instituciones_subdominio_no_reservado",
                table: "instituciones",
                sql: "subdominio NOT IN ('admin', 'api', 'app', 'mail', 'static', 'status', 'www')");
        }
    }
}
