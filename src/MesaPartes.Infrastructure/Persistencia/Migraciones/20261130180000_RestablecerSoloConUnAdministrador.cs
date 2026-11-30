using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    [DbContext(typeof(MesaPartesDbContext))]
    [Migration("20261130180000_RestablecerSoloConUnAdministrador")]
    public partial class RestablecerSoloConUnAdministrador : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // T156 (P074, FR-040 d). Escrito a mano y sin cambios en el modelo (sin archivo Designer ni cambios en la instantánea):
            // reemplaza la función SECURITY DEFINER para que la plataforma solo restablezca el segundo factor cuando la institución
            // tiene un único administrador activo; con varios se niega con `varios_administradores`.
            migrationBuilder.Sql(LectorDeScripts.Leer("restablecer_segundo_factor_de_administrador.sql"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // La función anterior ya no existe como script: volver atrás conserva la función vigente, que sigue siendo válida.
        }
    }
}
