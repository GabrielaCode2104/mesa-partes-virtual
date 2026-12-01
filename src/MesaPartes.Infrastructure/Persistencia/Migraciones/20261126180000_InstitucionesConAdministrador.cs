using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    [DbContext(typeof(MesaPartesDbContext))]
    [Migration("20261126180000_InstitucionesConAdministrador")]
    public partial class InstitucionesConAdministrador : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // T149 (P064). Escrito a mano y sin cambios en el modelo (por eso no lleva archivo Designer ni toca la instantánea): crea la
            // función SECURITY DEFINER que dice qué instituciones ya tienen administrador, para la lista del superadministrador.
            migrationBuilder.Sql(LectorDeScripts.Leer("instituciones_con_administrador.sql"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS instituciones_con_administrador();");
        }
    }
}
