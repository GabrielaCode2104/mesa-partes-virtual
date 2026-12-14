using MesaPartes.Infrastructure.Persistencia.Semillas;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <summary>
    /// T479 (enmienda 31, FR-015): corrige en su lugar los tres textos legales provisionales de la versión 1 para que dejen de
    /// mencionar el celular como medio de verificación o de aviso. Solo cambia <c>contenido</c> y <c>contenido_hash</c> por
    /// identificador; las aceptaciones guardan la referencia al texto y siguen válidas. Es de datos: no cambia el modelo.
    /// </summary>
    public partial class TextosLegalesSinCelular : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var sentencia in TextosLegalesIniciales.SentenciasDeActualizacion())
            {
                migrationBuilder.Sql(sentencia);
            }
        }

        /// <summary>No devuelve el texto anterior: el celular como medio de aviso ya no es una decisión vigente (enmienda 30).</summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
