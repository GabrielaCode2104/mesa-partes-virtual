using System;
using MesaPartes.Infrastructure.Persistencia.Semillas;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RegistroDeAdministrados : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "aceptaciones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    texto_legal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    aceptada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_aceptaciones", x => x.id);
                    table.ForeignKey(
                        name: "fk_aceptaciones_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_aceptaciones_textos_legales_texto_legal_id",
                        column: x => x.texto_legal_id,
                        principalTable: "textos_legales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_aceptaciones_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "casillas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    estado = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    activada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_casillas", x => x.id);
                    table.CheckConstraint("ck_casillas_estado", "estado IN ('activa', 'cerrada')");
                    table.ForeignKey(
                        name: "fk_casillas_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_casillas_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "registros_pendientes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dni_idx = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    correo_idx = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    datos = table.Column<byte[]>(type: "bytea", nullable: false),
                    contrasena_hash = table.Column<string>(type: "text", nullable: false),
                    terminos_notificacion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    datos_personales_id = table.Column<Guid>(type: "uuid", nullable: false),
                    declaracion_jurada_id = table.Column<Guid>(type: "uuid", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expira_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_registros_pendientes", x => x.id);
                    table.ForeignKey(
                        name: "fk_registros_pendientes_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_registros_pendientes_textos_legales_datos_personales_id",
                        column: x => x.datos_personales_id,
                        principalTable: "textos_legales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_registros_pendientes_textos_legales_declaracion_jurada_id",
                        column: x => x.declaracion_jurada_id,
                        principalTable: "textos_legales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_registros_pendientes_textos_legales_terminos_notificacion_id",
                        column: x => x.terminos_notificacion_id,
                        principalTable: "textos_legales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_aceptaciones_institucion_id",
                table: "aceptaciones",
                column: "institucion_id");

            migrationBuilder.CreateIndex(
                name: "ix_aceptaciones_texto_legal_id",
                table: "aceptaciones",
                column: "texto_legal_id");

            migrationBuilder.CreateIndex(
                name: "ux_aceptaciones_usuario_texto",
                table: "aceptaciones",
                columns: new[] { "usuario_id", "texto_legal_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_casillas_institucion",
                table: "casillas",
                column: "institucion_id");

            migrationBuilder.CreateIndex(
                name: "ux_casillas_usuario",
                table: "casillas",
                column: "usuario_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_registros_pendientes_correo",
                table: "registros_pendientes",
                columns: new[] { "institucion_id", "correo_idx" });

            migrationBuilder.CreateIndex(
                name: "ix_registros_pendientes_datos_personales_id",
                table: "registros_pendientes",
                column: "datos_personales_id");

            migrationBuilder.CreateIndex(
                name: "ix_registros_pendientes_declaracion_jurada_id",
                table: "registros_pendientes",
                column: "declaracion_jurada_id");

            migrationBuilder.CreateIndex(
                name: "ix_registros_pendientes_dni",
                table: "registros_pendientes",
                columns: new[] { "institucion_id", "dni_idx" });

            migrationBuilder.CreateIndex(
                name: "ix_registros_pendientes_expira",
                table: "registros_pendientes",
                column: "expira_en");

            migrationBuilder.CreateIndex(
                name: "ix_registros_pendientes_terminos_notificacion_id",
                table: "registros_pendientes",
                column: "terminos_notificacion_id");

            migrationBuilder.AddForeignKey(
                name: "fk_codigos_verificacion_registros_pendientes_registro_pendient~",
                table: "codigos_verificacion",
                column: "registro_pendiente_id",
                principalTable: "registros_pendientes",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            // T094. Escrito a mano sobre lo que generó EF: aislamiento por institución (RLS con la política común) en las tres tablas.
            migrationBuilder.HabilitarRls("casillas");
            migrationBuilder.HabilitarRls("aceptaciones");
            migrationBuilder.HabilitarRls("registros_pendientes");

            // Las aceptaciones son de solo inserción (FR-015, data-model.md): la aplicación no las actualiza ni las borra.
            migrationBuilder.Sql("REVOKE UPDATE, DELETE ON aceptaciones FROM mpv_app;");

            // T095. Siembra provisional de los tres textos legales (versión 1); los definitivos (T096) entran como versión 2.
            foreach (var texto in TextosLegalesIniciales.Version1)
            {
                migrationBuilder.Sql(
                    "INSERT INTO textos_legales (id, tipo, version, titulo, contenido, contenido_hash, vigente_desde) VALUES (" +
                    $"'{texto.Id}', '{texto.Tipo}', 1, {Literal(texto.Titulo)}, {Literal(texto.Contenido)}, " +
                    $"encode(sha256(convert_to({Literal(texto.Contenido)}, 'UTF8')), 'hex'), now()) ON CONFLICT DO NOTHING;");
            }
        }

        private static string Literal(string texto) => "'" + texto.Replace("'", "''", StringComparison.Ordinal) + "'";

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM textos_legales WHERE version = 1 AND id IN ('0197b000-0000-7000-8000-000000000001', '0197b000-0000-7000-8000-000000000002', '0197b000-0000-7000-8000-000000000003');");
            migrationBuilder.DropForeignKey(
                name: "fk_codigos_verificacion_registros_pendientes_registro_pendient~",
                table: "codigos_verificacion");

            migrationBuilder.DropTable(
                name: "aceptaciones");

            migrationBuilder.DropTable(
                name: "casillas");

            migrationBuilder.DropTable(
                name: "registros_pendientes");
        }
    }
}
