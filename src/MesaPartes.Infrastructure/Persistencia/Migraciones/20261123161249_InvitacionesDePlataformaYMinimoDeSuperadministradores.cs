using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class InvitacionesDePlataformaYMinimoDeSuperadministradores : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "invitaciones_plataforma",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombres = table.Column<byte[]>(type: "bytea", nullable: false),
                    correo = table.Column<byte[]>(type: "bytea", nullable: false),
                    correo_idx = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    expira_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    usada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    creada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invitaciones_plataforma", x => x.id);
                    table.ForeignKey(
                        name: "fk_invitaciones_plataforma_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_invitaciones_plataforma_correo",
                table: "invitaciones_plataforma",
                column: "correo_idx");

            migrationBuilder.CreateIndex(
                name: "ix_invitaciones_plataforma_usuario_id",
                table: "invitaciones_plataforma",
                column: "usuario_id");

            migrationBuilder.CreateIndex(
                name: "ux_invitaciones_plataforma_token",
                table: "invitaciones_plataforma",
                column: "token_hash",
                unique: true);

            // T065 (P026). Escrito a mano: RLS de solo plataforma y disparador del mínimo de superadministradores.
            migrationBuilder.HabilitarRlsSoloPlataforma("invitaciones_plataforma");
            migrationBuilder.Sql(LectorDeScripts.Leer("minimo_superadministradores.sql"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS tr_minimo_superadministradores ON usuarios;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS impedir_menos_de_dos_superadministradores();");
            migrationBuilder.DropTable(
                name: "invitaciones_plataforma");
        }
    }
}
