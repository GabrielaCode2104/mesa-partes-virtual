using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ReenvioDeInvitacionDelPrimerAdministrador : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // T143. Escrito a mano. Reemplaza la función de T080 (que no recibía el reloj ni reenviaba): el script borra la
            // firma anterior, crea la nueva e invalida las invitaciones de administrador sin usar al invitar otra vez.
            migrationBuilder.Sql(LectorDeScripts.Leer("invitar_primer_administrador.sql"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // No se restaura la firma de T080: la función nueva es compatible con el resto de la migración anterior, y esa
            // migración borra la función al revertirse.
        }
    }
}
