using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PresentacionDelTramite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "borradores_presentacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tramite_id = table.Column<Guid>(type: "uuid", nullable: false),
                    solicitante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    para_quien = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    situacion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    grado = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    anio_egreso = table.Column<int>(type: "integer", nullable: true),
                    relacion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    beneficiario_nombres = table.Column<byte[]>(type: "bytea", nullable: true),
                    beneficiario_dni = table.Column<byte[]>(type: "bytea", nullable: true),
                    beneficiario_dni_idx = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expira_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_borradores_presentacion", x => x.id);
                    table.CheckConstraint("ck_borradores_datos_del_beneficiario", "(para_quien = 'propio' AND beneficiario_dni IS NULL AND beneficiario_nombres IS NULL) OR (para_quien = 'representacion' AND beneficiario_dni IS NOT NULL AND beneficiario_nombres IS NOT NULL)");
                    table.CheckConstraint("ck_borradores_para_quien", "para_quien IN ('propio', 'representacion')");
                    table.CheckConstraint("ck_borradores_relacion", "relacion IN ('propio', 'padre', 'madre', 'apoderado')");
                    table.CheckConstraint("ck_borradores_situacion", "situacion IN ('estudiante', 'exalumno')");
                    table.CheckConstraint("ck_borradores_vencimiento", "expira_en > creado_en");
                    table.ForeignKey(
                        name: "fk_borradores_presentacion_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_borradores_presentacion_usuarios_solicitante_id",
                        column: x => x.solicitante_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "contadores_expediente",
                columns: table => new
                {
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    anio = table.Column<int>(type: "integer", nullable: false),
                    ultimo = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_contadores_expediente", x => new { x.institucion_id, x.anio });
                    table.CheckConstraint("ck_contadores_expediente_ultimo", "ultimo BETWEEN 0 AND 999999");
                    table.ForeignKey(
                        name: "fk_contadores_expediente_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "expedientes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    anio = table.Column<int>(type: "integer", nullable: false),
                    numero = table.Column<int>(type: "integer", nullable: false),
                    tramite_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tramite_congelado = table.Column<string>(type: "jsonb", nullable: false),
                    costo_congelado = table.Column<decimal>(type: "numeric(10,2)", nullable: false),
                    solicitante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    area_actual_id = table.Column<Guid>(type: "uuid", nullable: false),
                    persona_asignada_id = table.Column<Guid>(type: "uuid", nullable: true),
                    paso_ruta_actual = table.Column<int>(type: "integer", nullable: false),
                    presentado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    inicio_plazo_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    vence_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    por_vencer_desde = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    clave_solicitud = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_expedientes", x => x.id);
                    table.CheckConstraint("ck_expedientes_costo", "costo_congelado >= 0");
                    table.CheckConstraint("ck_expedientes_estado", "estado IN ('pendiente_pago', 'en_revision', 'observado', 'derivado', 'en_atencion', 'para_aprobacion', 'resuelto', 'notificado', 'archivado')");
                    table.CheckConstraint("ck_expedientes_numero", "numero BETWEEN 1 AND 999999");
                    table.CheckConstraint("ck_expedientes_version", "version >= 1");
                    table.ForeignKey(
                        name: "fk_expedientes_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_expedientes_usuarios_persona_asignada_id",
                        column: x => x.persona_asignada_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_expedientes_usuarios_solicitante_id",
                        column: x => x.solicitante_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "adjuntos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    borrador_id = table.Column<Guid>(type: "uuid", nullable: true),
                    expediente_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rol = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    requisito_id = table.Column<Guid>(type: "uuid", nullable: true),
                    nombre_original = table.Column<byte[]>(type: "bytea", nullable: false),
                    tipo_contenido = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    tamano_bytes = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    clave_objeto = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    subido_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_adjuntos", x => x.id);
                    table.CheckConstraint("ck_adjuntos_borrador_o_expediente", "num_nonnulls(borrador_id, expediente_id) = 1");
                    table.CheckConstraint("ck_adjuntos_rol", "rol IN ('requisito', 'subsanacion', 'respuesta')");
                    table.CheckConstraint("ck_adjuntos_sha256", "sha256 ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_adjuntos_tamano", "tamano_bytes BETWEEN 1 AND 5242880");
                    table.CheckConstraint("ck_adjuntos_tipo_contenido", "tipo_contenido IN ('pdf', 'jpeg', 'png')");
                    table.ForeignKey(
                        name: "fk_adjuntos_borradores_presentacion_borrador_id",
                        column: x => x.borrador_id,
                        principalTable: "borradores_presentacion",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_adjuntos_expedientes_expediente_id",
                        column: x => x.expediente_id,
                        principalTable: "expedientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_adjuntos_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "beneficiarios",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    expediente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombres = table.Column<byte[]>(type: "bytea", nullable: false),
                    dni = table.Column<byte[]>(type: "bytea", nullable: false),
                    dni_idx = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    situacion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    grado = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    anio_egreso = table.Column<int>(type: "integer", nullable: true),
                    relacion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_beneficiarios", x => x.id);
                    table.CheckConstraint("ck_beneficiarios_grado_o_egreso", "grado IS NOT NULL OR anio_egreso IS NOT NULL");
                    table.CheckConstraint("ck_beneficiarios_relacion", "relacion IN ('propio', 'padre', 'madre', 'apoderado')");
                    table.CheckConstraint("ck_beneficiarios_situacion", "situacion IN ('estudiante', 'exalumno')");
                    table.ForeignKey(
                        name: "fk_beneficiarios_expedientes_expediente_id",
                        column: x => x.expediente_id,
                        principalTable: "expedientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_beneficiarios_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "constancias",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    expediente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    codigo = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    contenido_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    referencia_id = table.Column<Guid>(type: "uuid", nullable: true),
                    emitida_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_constancias", x => x.id);
                    table.CheckConstraint("ck_constancias_contenido_hash", "contenido_hash ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_constancias_tipo", "tipo IN ('presentacion', 'pago', 'notificacion')");
                    table.ForeignKey(
                        name: "fk_constancias_expedientes_expediente_id",
                        column: x => x.expediente_id,
                        principalTable: "expedientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_constancias_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "movimientos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    expediente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    secuencia = table.Column<int>(type: "integer", nullable: false),
                    accion = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_rol = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    comentario = table.Column<byte[]>(type: "bytea", nullable: true),
                    es_desvio = table.Column<bool>(type: "boolean", nullable: false),
                    ocurrido_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_movimientos", x => x.id);
                    table.CheckConstraint("ck_movimientos_secuencia", "secuencia >= 1");
                    table.ForeignKey(
                        name: "fk_movimientos_expedientes_expediente_id",
                        column: x => x.expediente_id,
                        principalTable: "expedientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_movimientos_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_movimientos_usuarios_actor_id",
                        column: x => x.actor_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_adjuntos_borrador",
                table: "adjuntos",
                column: "borrador_id");

            migrationBuilder.CreateIndex(
                name: "ix_adjuntos_expediente",
                table: "adjuntos",
                column: "expediente_id");

            migrationBuilder.CreateIndex(
                name: "ix_adjuntos_institucion_id",
                table: "adjuntos",
                column: "institucion_id");

            migrationBuilder.CreateIndex(
                name: "ux_adjuntos_clave_objeto",
                table: "adjuntos",
                column: "clave_objeto",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_beneficiarios_institucion_dni_idx",
                table: "beneficiarios",
                columns: new[] { "institucion_id", "dni_idx" });

            migrationBuilder.CreateIndex(
                name: "ux_beneficiarios_expediente",
                table: "beneficiarios",
                column: "expediente_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_borradores_expira_en",
                table: "borradores_presentacion",
                column: "expira_en");

            migrationBuilder.CreateIndex(
                name: "ix_borradores_institucion_solicitante",
                table: "borradores_presentacion",
                columns: new[] { "institucion_id", "solicitante_id" });

            migrationBuilder.CreateIndex(
                name: "ix_borradores_presentacion_solicitante_id",
                table: "borradores_presentacion",
                column: "solicitante_id");

            migrationBuilder.CreateIndex(
                name: "ix_constancias_expediente",
                table: "constancias",
                column: "expediente_id");

            migrationBuilder.CreateIndex(
                name: "ux_constancias_institucion_codigo",
                table: "constancias",
                columns: new[] { "institucion_id", "codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_expedientes_institucion_area_estado",
                table: "expedientes",
                columns: new[] { "institucion_id", "area_actual_id", "estado" });

            migrationBuilder.CreateIndex(
                name: "ix_expedientes_institucion_estado",
                table: "expedientes",
                columns: new[] { "institucion_id", "estado" });

            migrationBuilder.CreateIndex(
                name: "ix_expedientes_institucion_vence",
                table: "expedientes",
                columns: new[] { "institucion_id", "vence_en" });

            migrationBuilder.CreateIndex(
                name: "ix_expedientes_persona_asignada_id",
                table: "expedientes",
                column: "persona_asignada_id");

            migrationBuilder.CreateIndex(
                name: "ix_expedientes_solicitante_id",
                table: "expedientes",
                column: "solicitante_id");

            migrationBuilder.CreateIndex(
                name: "ux_expedientes_institucion_anio_numero",
                table: "expedientes",
                columns: new[] { "institucion_id", "anio", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_expedientes_institucion_solicitante_clave",
                table: "expedientes",
                columns: new[] { "institucion_id", "solicitante_id", "clave_solicitud" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_movimientos_actor_id",
                table: "movimientos",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "ix_movimientos_institucion_id",
                table: "movimientos",
                column: "institucion_id");

            migrationBuilder.CreateIndex(
                name: "ux_movimientos_expediente_secuencia",
                table: "movimientos",
                columns: new[] { "expediente_id", "secuencia" },
                unique: true);

            // Claves foráneas compuestas con institucion_id: ninguna fila de la presentación apunta a un trámite, un área, un
            // borrador o un expediente de otra institución, aunque alguien escriba SQL directo.
            migrationBuilder.Sql("ALTER TABLE expedientes ADD CONSTRAINT uq_expedientes_institucion_id UNIQUE (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE borradores_presentacion ADD CONSTRAINT uq_borradores_presentacion_institucion_id UNIQUE (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE expedientes ADD CONSTRAINT fk_expedientes_tramite_institucion " +
                "FOREIGN KEY (institucion_id, tramite_id) REFERENCES tramites (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE expedientes ADD CONSTRAINT fk_expedientes_area_actual_institucion " +
                "FOREIGN KEY (institucion_id, area_actual_id) REFERENCES areas (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE borradores_presentacion ADD CONSTRAINT fk_borradores_presentacion_tramite_institucion " +
                "FOREIGN KEY (institucion_id, tramite_id) REFERENCES tramites (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE movimientos ADD CONSTRAINT fk_movimientos_expediente_institucion " +
                "FOREIGN KEY (institucion_id, expediente_id) REFERENCES expedientes (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE beneficiarios ADD CONSTRAINT fk_beneficiarios_expediente_institucion " +
                "FOREIGN KEY (institucion_id, expediente_id) REFERENCES expedientes (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE constancias ADD CONSTRAINT fk_constancias_expediente_institucion " +
                "FOREIGN KEY (institucion_id, expediente_id) REFERENCES expedientes (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE adjuntos ADD CONSTRAINT fk_adjuntos_expediente_institucion " +
                "FOREIGN KEY (institucion_id, expediente_id) REFERENCES expedientes (institucion_id, id);");
            migrationBuilder.Sql(
                "ALTER TABLE adjuntos ADD CONSTRAINT fk_adjuntos_borrador_institucion " +
                "FOREIGN KEY (institucion_id, borrador_id) REFERENCES borradores_presentacion (institucion_id, id) ON DELETE CASCADE;");

            // RLS forzada; los movimientos y las constancias además son de solo inserción.
            migrationBuilder.HabilitarRlsDeTabla("expedientes");
            migrationBuilder.HabilitarRlsDeTabla("beneficiarios");
            migrationBuilder.HabilitarRlsDeTabla("borradores_presentacion");
            migrationBuilder.HabilitarRlsDeTabla("adjuntos");
            migrationBuilder.HabilitarRlsDeTabla("contadores_expediente");
            migrationBuilder.HabilitarRlsDeTablaDeSoloInsercion("movimientos");
            migrationBuilder.HabilitarRlsDeTablaDeSoloInsercion("constancias");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "adjuntos");

            migrationBuilder.DropTable(
                name: "beneficiarios");

            migrationBuilder.DropTable(
                name: "constancias");

            migrationBuilder.DropTable(
                name: "contadores_expediente");

            migrationBuilder.DropTable(
                name: "movimientos");

            migrationBuilder.DropTable(
                name: "borradores_presentacion");

            migrationBuilder.DropTable(
                name: "expedientes");
        }
    }
}
