using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    [DbContext(typeof(MesaPartesDbContext))]
    [Migration("20261130170000_RestablecerSegundoFactorDeAdministrador")]
    public partial class RestablecerSegundoFactorDeAdministrador : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // T114 (FR-040). Escrito a mano y sin cambios en el modelo (por eso no lleva archivo Designer ni toca la instantánea): crea la
            // función SECURITY DEFINER con la que el superadministrador restablece el segundo factor del administrador de una
            // institución sin acceder a sus datos.
            migrationBuilder.Sql(LectorDeScripts.Leer("restablecer_segundo_factor_de_administrador.sql"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS restablecer_segundo_factor_de_administrador(uuid, uuid, text, timestamptz);");
        }
    }
}
