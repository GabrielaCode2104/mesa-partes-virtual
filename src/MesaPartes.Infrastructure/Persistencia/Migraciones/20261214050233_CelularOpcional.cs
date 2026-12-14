using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <summary>
    /// T471 (enmienda 30, R-232): <c>usuarios.celular</c> admite nulo. Solo quita <c>NOT NULL</c>; los celulares guardados no se tocan.
    /// </summary>
    public partial class CelularOpcional : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<byte[]>(
                name: "celular",
                table: "usuarios",
                type: "bytea",
                nullable: true,
                oldClrType: typeof(byte[]),
                oldType: "bytea");
        }

        /// <summary>
        /// Vuelve a exigir el celular. Sin valor por defecto: un byte vacío no es un sobre cifrado válido, así que, si ya hay cuentas
        /// sin celular, la reversión falla en lugar de inventar datos.
        /// </summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<byte[]>(
                name: "celular",
                table: "usuarios",
                type: "bytea",
                nullable: false,
                oldClrType: typeof(byte[]),
                oldType: "bytea",
                oldNullable: true);
        }
    }
}
