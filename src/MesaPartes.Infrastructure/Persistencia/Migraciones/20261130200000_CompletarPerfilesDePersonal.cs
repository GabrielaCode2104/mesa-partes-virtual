using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    [DbContext(typeof(MesaPartesDbContext))]
    [Migration("20261130200000_CompletarPerfilesDePersonal")]
    public partial class CompletarPerfilesDePersonal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // T164 (P079). Escrita a mano y sin cambios en el modelo (sin archivo Designer ni cambios en la instantánea): crea el perfil
            // de personal que falta a quienes activaron una invitación antes de que existiera la tabla, para que aparezcan en la lista.
            migrationBuilder.Sql(LectorDeScripts.Leer("completar_perfiles_de_personal.sql"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Los perfiles creados son datos válidos: volver atrás no los borra.
        }
    }
}
