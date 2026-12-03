using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MesaPartes.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PagosConMercadoPago : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "credenciales_pago",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    modo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    access_token = table.Column<byte[]>(type: "bytea", nullable: false),
                    webhook_secret = table.Column<byte[]>(type: "bytea", nullable: false),
                    token_fin = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    verificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_por = table.Column<Guid>(type: "uuid", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_credenciales_pago", x => x.id);
                    table.CheckConstraint("ck_credenciales_pago_modo", "modo IN ('prueba', 'produccion')");
                    table.CheckConstraint("ck_credenciales_pago_token_fin", "char_length(token_fin) = 4");
                    table.ForeignKey(
                        name: "fk_credenciales_pago_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "eventos_pago",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    x_request_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    resultado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    recibido_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_eventos_pago", x => x.id);
                    table.CheckConstraint("ck_eventos_pago_resultado", "resultado IN ('aplicado', 'duplicado', 'ignorado', 'discrepancia', 'error_consulta')");
                    table.ForeignKey(
                        name: "fk_eventos_pago_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pagos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    institucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    expediente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    monto = table.Column<decimal>(type: "numeric(10,2)", nullable: false),
                    moneda = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    modo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    referencia = table.Column<string>(type: "character varying(33)", maxLength: 33, nullable: false),
                    orden_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    pago_proveedor_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    estado_proveedor = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    medio_pago = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    requiere_revision = table.Column<bool>(type: "boolean", nullable: false),
                    requiere_reembolso = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    aprobado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pagos", x => x.id);
                    table.CheckConstraint("ck_pagos_estado", "estado IN ('pendiente', 'aprobado', 'rechazado', 'reembolsado')");
                    table.CheckConstraint("ck_pagos_modo", "modo IN ('simulado', 'prueba', 'produccion')");
                    table.CheckConstraint("ck_pagos_moneda", "moneda = 'PEN'");
                    table.CheckConstraint("ck_pagos_monto", "monto > 0");
                    table.CheckConstraint("ck_pagos_referencia", "referencia ~ '^p[0-9a-f]{32}$'");
                    table.ForeignKey(
                        name: "fk_pagos_expedientes_expediente_id",
                        column: x => x.expediente_id,
                        principalTable: "expedientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_pagos_instituciones_institucion_id",
                        column: x => x.institucion_id,
                        principalTable: "instituciones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_credenciales_pago_institucion",
                table: "credenciales_pago",
                column: "institucion_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_eventos_pago_institucion_orden_request",
                table: "eventos_pago",
                columns: new[] { "institucion_id", "orden_id", "x_request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_pagos_expediente_id",
                table: "pagos",
                column: "expediente_id");

            migrationBuilder.CreateIndex(
                name: "ix_pagos_institucion_expediente_creado",
                table: "pagos",
                columns: new[] { "institucion_id", "expediente_id", "creado_en" });

            migrationBuilder.CreateIndex(
                name: "ux_pagos_institucion_orden",
                table: "pagos",
                columns: new[] { "institucion_id", "orden_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_pagos_institucion_pago_proveedor",
                table: "pagos",
                columns: new[] { "institucion_id", "pago_proveedor_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_pagos_institucion_referencia",
                table: "pagos",
                columns: new[] { "institucion_id", "referencia" },
                unique: true);

            // Clave foránea compuesta con institucion_id: un pago nunca apunta a un expediente de otra institución, aunque alguien
            // escriba SQL directo (T272).
            migrationBuilder.Sql(
                "ALTER TABLE pagos ADD CONSTRAINT fk_pagos_expediente_institucion " +
                "FOREIGN KEY (institucion_id, expediente_id) REFERENCES expedientes (institucion_id, id);");

            // RLS forzada en las tres tablas; los eventos de pago además son de solo inserción (data-model.md, RLS).
            migrationBuilder.HabilitarRlsDeTabla("pagos");
            migrationBuilder.HabilitarRlsDeTabla("credenciales_pago");
            migrationBuilder.HabilitarRlsDeTablaDeSoloInsercion("eventos_pago");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "credenciales_pago");

            migrationBuilder.DropTable(
                name: "eventos_pago");

            migrationBuilder.DropTable(
                name: "pagos");
        }
    }
}
