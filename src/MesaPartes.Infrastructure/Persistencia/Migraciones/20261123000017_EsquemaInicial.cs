using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MesaPartes.Infrastructure.Persistencia;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class EsquemaInicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "instituciones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    tipo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    subdominio = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    estado = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    logotipo_clave = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    color_institucional = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    creada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_instituciones", x => x.id);
                    table.CheckConstraint("ck_instituciones_color_institucional", "color_institucional ~ '^#[0-9A-Fa-f]{6}$'");
                    table.CheckConstraint("ck_instituciones_estado", "estado IN ('activa', 'desactivada')");
                    table.CheckConstraint("ck_instituciones_nombre_longitud", "char_length(nombre) BETWEEN 3 AND 150");
                    table.CheckConstraint("ck_instituciones_subdominio_formato", "subdominio ~ '^[a-z0-9][a-z0-9-]{1,28}[a-z0-9]$'");
                    table.CheckConstraint("ck_instituciones_subdominio_no_reservado", "subdominio NOT IN ('admin', 'api', 'app', 'mail', 'static', 'status', 'www')");
                    table.CheckConstraint("ck_instituciones_tipo", "tipo IN ('publica', 'privada')");
                });

            migrationBuilder.CreateTable(
                name: "textos_legales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    titulo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    contenido = table.Column<string>(type: "text", nullable: false),
                    contenido_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    vigente_desde = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_textos_legales", x => x.id);
                    table.CheckConstraint("ck_textos_legales_tipo", "tipo IN ('terminos_notificacion', 'datos_personales', 'declaracion_jurada')");
                    table.CheckConstraint("ck_textos_legales_version", "version >= 1");
                });

            migrationBuilder.CreateTable(
                name: "claves_institucion",
                columns: table => new
                {
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    es_activa = table.Column<bool>(type: "boolean", nullable: false),
                    dek_envuelta = table.Column<byte[]>(type: "bytea", nullable: false),
                    clave_indice_envuelta = table.Column<byte[]>(type: "bytea", nullable: false),
                    creada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    retirada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_claves_institucion", x => new { x.institucion_id, x.version });
                    table.CheckConstraint("ck_claves_institucion_retirada", "NOT (es_activa AND retirada_en IS NOT NULL)");
                    table.CheckConstraint("ck_claves_institucion_version", "version >= 1");
                    table.ForeignKey(
                        name: "fk_claves_institucion_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mensajes_salientes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    canal = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    plantilla = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    destinatario = table.Column<byte[]>(type: "bytea", nullable: false),
                    parametros = table.Column<byte[]>(type: "bytea", nullable: true),
                    estado = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    intentos = table.Column<int>(type: "integer", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    enviado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mensajes_salientes", x => x.id);
                    table.CheckConstraint("ck_mensajes_salientes_canal", "canal IN ('correo', 'sms')");
                    table.CheckConstraint("ck_mensajes_salientes_enviado", "(estado = 'enviado') = (enviado_en IS NOT NULL)");
                    table.CheckConstraint("ck_mensajes_salientes_estado", "estado IN ('pendiente', 'enviado', 'fallido')");
                    table.CheckConstraint("ck_mensajes_salientes_intentos", "intentos >= 0");
                    table.ForeignKey(
                        name: "fk_mensajes_salientes_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "usuarios",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    correo_idx = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    dni = table.Column<byte[]>(type: "bytea", nullable: false),
                    correo = table.Column<byte[]>(type: "bytea", nullable: false),
                    celular = table.Column<byte[]>(type: "bytea", nullable: false),
                    nombres = table.Column<byte[]>(type: "bytea", nullable: false),
                    clave_autenticador = table.Column<byte[]>(type: "bytea", nullable: true),
                    correo_verificado = table.Column<bool>(type: "boolean", nullable: false),
                    celular_verificado = table.Column<bool>(type: "boolean", nullable: false),
                    ultimo_paso_totp = table.Column<long>(type: "bigint", nullable: true),
                    estado = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    es_superadministrador = table.Column<bool>(type: "boolean", nullable: false),
                    contrasena_cambiada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    dni_idx = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    hash_contrasena = table.Column<string>(type: "text", nullable: true),
                    sello_seguridad = table.Column<string>(type: "text", nullable: true),
                    segundo_factor_activo = table.Column<bool>(type: "boolean", nullable: false),
                    bloqueado_hasta = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    intentos_fallidos = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_usuarios", x => x.id);
                    table.CheckConstraint("ck_usuarios_estado", "estado IN ('activo', 'de_baja')");
                    table.CheckConstraint("ck_usuarios_intentos_fallidos", "intentos_fallidos >= 0");
                    table.CheckConstraint("ck_usuarios_superadministrador_sin_institucion", "NOT es_superadministrador OR institucion_id IS NULL");
                    table.ForeignKey(
                        name: "fk_usuarios_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "invitaciones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    nombres = table.Column<byte[]>(type: "bytea", nullable: false),
                    correo = table.Column<byte[]>(type: "bytea", nullable: false),
                    correo_idx = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    rol = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    area_id = table.Column<Guid>(type: "uuid", nullable: true),
                    token_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    expira_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    usada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    creada_por = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invitaciones", x => x.id);
                    table.CheckConstraint("ck_invitaciones_area_responsable", "rol <> 'responsable_area' OR area_id IS NOT NULL");
                    table.CheckConstraint("ck_invitaciones_rol", "rol IN ('mesa_partes', 'responsable_area', 'director', 'administrador_institucion')");
                    table.ForeignKey(
                        name: "fk_invitaciones_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_invitaciones_usuarios_creada_por",
                        column: x => x.creada_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_invitaciones_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sesiones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    estado = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    creada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ultimo_uso = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expira_inactividad = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expira_absoluta = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revocada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    motivo_revocacion = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sesiones", x => x.id);
                    table.CheckConstraint("ck_sesiones_estado", "estado IN ('pendiente_segundo_factor', 'pendiente_configurar', 'activa', 'revocada')");
                    table.CheckConstraint("ck_sesiones_revocada", "(estado = 'revocada') = (revocada_en IS NOT NULL)");
                    table.CheckConstraint("ck_sesiones_vigencias", "expira_absoluta >= creada_en");
                    table.ForeignKey(
                        name: "fk_sesiones_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sesiones_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tokens_usuario",
                columns: table => new
                {
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    proveedor = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    nombre = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    valor = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tokens_usuario", x => new { x.usuario_id, x.proveedor, x.nombre });
                    table.ForeignKey(
                        name: "fk_tokens_usuario_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "codigos_verificacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    registro_pendiente_id = table.Column<Guid>(type: "uuid", nullable: true),
                    invitacion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    canal = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    proposito = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    codigo_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    intentos = table.Column<int>(type: "integer", nullable: false),
                    expira_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    usado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_codigos_verificacion", x => x.id);
                    table.CheckConstraint("ck_codigos_verificacion_canal", "canal IN ('correo', 'sms')");
                    table.CheckConstraint("ck_codigos_verificacion_intentos", "intentos >= 0");
                    table.CheckConstraint("ck_codigos_verificacion_invitacion", "(proposito = 'activacion_invitacion') = (invitacion_id IS NOT NULL)");
                    table.CheckConstraint("ck_codigos_verificacion_proposito", "proposito IN ('registro', 'activacion_invitacion')");
                    table.ForeignKey(
                        name: "fk_codigos_verificacion_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_codigos_verificacion_invitaciones_invitacion_id",
                        column: x => x.invitacion_id,
                        principalTable: "invitaciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_codigos_verificacion_usuarios_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ux_claves_institucion_activa",
                table: "claves_institucion",
                column: "institucion_id",
                unique: true,
                filter: "es_activa");

            migrationBuilder.CreateIndex(
                name: "ix_codigos_verificacion_expira_en",
                table: "codigos_verificacion",
                column: "expira_en");

            migrationBuilder.CreateIndex(
                name: "ix_codigos_verificacion_institucion_id",
                table: "codigos_verificacion",
                column: "institucion_id");

            migrationBuilder.CreateIndex(
                name: "ix_codigos_verificacion_invitacion",
                table: "codigos_verificacion",
                columns: new[] { "invitacion_id", "canal", "proposito" });

            migrationBuilder.CreateIndex(
                name: "ix_codigos_verificacion_registro",
                table: "codigos_verificacion",
                columns: new[] { "registro_pendiente_id", "canal", "proposito" });

            migrationBuilder.CreateIndex(
                name: "ix_codigos_verificacion_usuario_id",
                table: "codigos_verificacion",
                column: "usuario_id");

            migrationBuilder.CreateIndex(
                name: "ux_instituciones_subdominio",
                table: "instituciones",
                column: "subdominio",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_invitaciones_creada_por",
                table: "invitaciones",
                column: "creada_por");

            migrationBuilder.CreateIndex(
                name: "ix_invitaciones_institucion_correo",
                table: "invitaciones",
                columns: new[] { "institucion_id", "correo_idx" });

            migrationBuilder.CreateIndex(
                name: "ix_invitaciones_usuario_id",
                table: "invitaciones",
                column: "usuario_id");

            migrationBuilder.CreateIndex(
                name: "ux_invitaciones_token_hash",
                table: "invitaciones",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_mensajes_salientes_estado_creado_en",
                table: "mensajes_salientes",
                columns: new[] { "estado", "creado_en" });

            migrationBuilder.CreateIndex(
                name: "ix_mensajes_salientes_institucion_id",
                table: "mensajes_salientes",
                column: "institucion_id");

            migrationBuilder.CreateIndex(
                name: "ix_sesiones_institucion_estado",
                table: "sesiones",
                columns: new[] { "institucion_id", "estado" });

            migrationBuilder.CreateIndex(
                name: "ix_sesiones_usuario_estado",
                table: "sesiones",
                columns: new[] { "usuario_id", "estado" });

            migrationBuilder.CreateIndex(
                name: "ux_textos_legales_tipo_version",
                table: "textos_legales",
                columns: new[] { "tipo", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_usuarios_institucion_correo",
                table: "usuarios",
                columns: new[] { "institucion_id", "correo_idx" },
                unique: true,
                filter: "institucion_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_usuarios_institucion_dni",
                table: "usuarios",
                columns: new[] { "institucion_id", "dni_idx" },
                unique: true,
                filter: "institucion_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_usuarios_plataforma_correo",
                table: "usuarios",
                column: "correo_idx",
                unique: true,
                filter: "institucion_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_usuarios_plataforma_dni",
                table: "usuarios",
                column: "dni_idx",
                unique: true,
                filter: "institucion_id IS NULL");

            // ---------- Seguridad: lo que sigue se agrega a mano al código generado (T038, P022) ----------

            // Función de resolución previa de institución (T032); la ejecuta el migrador, que es su dueño.
            migrationBuilder.Sql(LectorDeScripts.Leer("resolver_subdominio.sql"));

            // Tablas con institución obligatoria: RLS con falla cerrada.
            migrationBuilder.HabilitarRls("codigos_verificacion");
            migrationBuilder.HabilitarRls("invitaciones");

            // Tablas con institución opcional (nula = plataforma).
            migrationBuilder.HabilitarRlsInstitucionOpcional("usuarios");
            migrationBuilder.HabilitarRlsInstitucionOpcional("sesiones");
            migrationBuilder.HabilitarRlsInstitucionOpcional("mensajes_salientes");

            // Tokens de Identity: sin institucion_id propio; son visibles solo si su usuario lo es.
            migrationBuilder.HabilitarRlsPorUsuario("tokens_usuario");

            // Plataforma: textos legales (lectura para todos; escritura solo por migraciones, es decir, por el migrador).
            migrationBuilder.Sql("REVOKE INSERT, UPDATE, DELETE ON TABLE textos_legales FROM mpv_app;");

            // Plataforma: claves de las instituciones. Solo el servicio de cifrado (mpv_cifrado) puede leerlas e insertarlas;
            // ni la API ni Hangfire tienen ningún permiso, y la política RLS se limita a ese rol (P022, R-05).
            migrationBuilder.Sql("REVOKE ALL ON TABLE claves_institucion FROM PUBLIC, mpv_app, mpv_hangfire;");
            migrationBuilder.Sql("GRANT SELECT, INSERT ON TABLE claves_institucion TO mpv_cifrado;");
            migrationBuilder.HabilitarRlsSoloParaRol("claves_institucion", "mpv_cifrado");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Las políticas y los permisos desaparecen con las tablas; la función se elimina aparte.
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS resolver_subdominio(text);");

            migrationBuilder.DropTable(
                name: "claves_institucion");

            migrationBuilder.DropTable(
                name: "codigos_verificacion");

            migrationBuilder.DropTable(
                name: "mensajes_salientes");

            migrationBuilder.DropTable(
                name: "sesiones");

            migrationBuilder.DropTable(
                name: "textos_legales");

            migrationBuilder.DropTable(
                name: "tokens_usuario");

            migrationBuilder.DropTable(
                name: "invitaciones");

            migrationBuilder.DropTable(
                name: "usuarios");

            migrationBuilder.DropTable(
                name: "instituciones");
        }
    }
}
