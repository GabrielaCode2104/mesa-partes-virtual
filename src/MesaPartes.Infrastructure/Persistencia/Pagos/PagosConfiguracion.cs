using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Pagos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Pagos;

/// <summary>
/// Tabla <c>pagos</c> (T272; data-model.md <c>pagos.*</c>): un intento de pago por fila, con la orden única por institución. La
/// clave foránea compuesta hacia el expediente, la RLS y los índices únicos parciales los crea la migración con SQL.
/// </summary>
public sealed class PagoConfiguracion : IEntityTypeConfiguration<Pago>
{
    /// <summary>Índice único parcial de un solo intento pendiente con orden por expediente (T385, enmienda 10, FR-277).</summary>
    public const string IndicePendienteConOrden = "ux_pagos_pendiente_con_orden";

    public void Configure(EntityTypeBuilder<Pago> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("pagos", tabla =>
        {
            tabla.HasCheckConstraint("ck_pagos_monto", "monto > 0");
            tabla.HasCheckConstraint("ck_pagos_moneda", $"moneda = '{Dinero.Moneda}'");
            tabla.HasCheckConstraint(
                "ck_pagos_estado",
                $"estado IN ('{EstadoDePago.Pendiente}', '{EstadoDePago.Aprobado}', '{EstadoDePago.Rechazado}', '{EstadoDePago.Reembolsado}')");
            tabla.HasCheckConstraint(
                "ck_pagos_modo", $"modo IN ('{ModoDePago.Simulado}', '{ModoDePago.Prueba}', '{ModoDePago.Produccion}')");
            tabla.HasCheckConstraint("ck_pagos_referencia", "referencia ~ '^p[0-9a-f]{32}$'");
        });
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();

        builder.Property(p => p.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(p => p.ExpedienteId).HasColumnName("expediente_id").IsRequired();
        builder.Property(p => p.Monto).HasColumnName("monto").HasColumnType("numeric(10,2)")
            .HasConversion(d => d.Monto, monto => Dinero.Crear(monto).Valor).IsRequired();
        builder.Property(p => p.Moneda).HasColumnName("moneda").HasMaxLength(3).IsRequired();
        builder.Property(p => p.Estado).HasColumnName("estado").HasMaxLength(20).IsRequired();
        builder.Property(p => p.Modo).HasColumnName("modo").HasMaxLength(20).IsRequired();
        builder.Property(p => p.Referencia).HasColumnName("referencia").HasMaxLength(ReferenciaDeExpediente.Longitud).IsRequired();
        builder.Property(p => p.OrdenId).HasColumnName("orden_id").HasMaxLength(64);
        builder.Property(p => p.PagoProveedorId).HasColumnName("pago_proveedor_id").HasMaxLength(64);
        builder.Property(p => p.EstadoProveedor).HasColumnName("estado_proveedor").HasMaxLength(100);
        builder.Property(p => p.MedioPago).HasColumnName("medio_pago").HasMaxLength(40);
        builder.Property(p => p.RequiereRevision).HasColumnName("requiere_revision").IsRequired();
        builder.Property(p => p.RequiereReembolso).HasColumnName("requiere_reembolso").IsRequired();
        builder.Property(p => p.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(p => p.AprobadoEn).HasColumnName("aprobado_en");
        builder.Property(p => p.UrlDePago).HasColumnName("url_de_pago").HasMaxLength(500); // T362, FR-277
        builder.Property(p => p.EstadoCambiadoEn).HasColumnName("estado_cambiado_en").IsRequired(); // T362, FR-284

        builder.HasOne<Institucion>().WithMany().HasForeignKey(p => p.InstitucionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Expediente>().WithMany().HasForeignKey(p => p.ExpedienteId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => new { p.InstitucionId, p.Referencia }).IsUnique().HasDatabaseName("ux_pagos_institucion_referencia");
        builder.HasIndex(p => new { p.InstitucionId, p.OrdenId }).IsUnique().HasDatabaseName("ux_pagos_institucion_orden");
        builder.HasIndex(p => new { p.InstitucionId, p.PagoProveedorId }).IsUnique().HasDatabaseName("ux_pagos_institucion_pago_proveedor");
        builder.HasIndex(p => new { p.InstitucionId, p.ExpedienteId, p.CreadoEn }).HasDatabaseName("ix_pagos_institucion_expediente_creado");
        builder.HasIndex(p => new { p.InstitucionId, p.ExpedienteId })
            .IsUnique()
            .HasFilter("estado = 'pendiente' AND url_de_pago IS NOT NULL")
            .HasDatabaseName(IndicePendienteConOrden);
    }
}

/// <summary>
/// Tabla <c>eventos_pago</c> (data-model.md <c>eventos_pago.*</c>, de solo inserción): la clave única
/// <c>(institucion_id, orden_id, x_request_id)</c> es la primera capa de la idempotencia (R-202).
/// </summary>
public sealed class EventoDePagoConfiguracion : IEntityTypeConfiguration<EventoDePago>
{
    public const string IndiceUnico = "ux_eventos_pago_institucion_orden_request";

    public void Configure(EntityTypeBuilder<EventoDePago> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("eventos_pago", tabla => tabla.HasCheckConstraint(
            "ck_eventos_pago_resultado",
            $"resultado IN ('{ResultadoDeEventoDePago.Aplicado}', '{ResultadoDeEventoDePago.Duplicado}', '{ResultadoDeEventoDePago.Ignorado}', " +
            $"'{ResultadoDeEventoDePago.Discrepancia}', '{ResultadoDeEventoDePago.ErrorConsulta}')"));
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();

        builder.Property(e => e.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(e => e.OrdenId).HasColumnName("orden_id").HasMaxLength(64).IsRequired();
        builder.Property(e => e.XRequestId).HasColumnName("x_request_id").HasMaxLength(128).IsRequired();
        builder.Property(e => e.Resultado).HasColumnName("resultado").HasMaxLength(20).IsRequired();
        builder.Property(e => e.RecibidoEn).HasColumnName("recibido_en").IsRequired();

        builder.HasOne<Institucion>().WithMany().HasForeignKey(e => e.InstitucionId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => new { e.InstitucionId, e.OrdenId, e.XRequestId }).IsUnique().HasDatabaseName(IndiceUnico);
    }
}

/// <summary>
/// Tabla <c>credenciales_pago</c> (data-model.md <c>credenciales_pago.*</c>, R-203): una fila por institución; el token y el
/// secreto van cifrados con el sobre de la institución y nunca se leen fuera del repositorio.
/// </summary>
public sealed class CredencialesDePagoConfiguracion : IEntityTypeConfiguration<CredencialesDePago>
{
    public void Configure(EntityTypeBuilder<CredencialesDePago> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("credenciales_pago", tabla =>
        {
            tabla.HasCheckConstraint("ck_credenciales_pago_modo", $"modo IN ('{ModoDePago.Prueba}', '{ModoDePago.Produccion}')");
            tabla.HasCheckConstraint("ck_credenciales_pago_token_fin", "char_length(token_fin) = 4");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Ignore(c => c.AccessTokenEnClaro);
        builder.Ignore(c => c.WebhookSecretEnClaro);

        builder.Property(c => c.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(c => c.Modo).HasColumnName("modo").HasMaxLength(20).IsRequired();
        builder.Property(c => c.AccessToken).HasColumnName("access_token").IsRequired();
        builder.Property(c => c.WebhookSecret).HasColumnName("webhook_secret").IsRequired();
        builder.Property(c => c.TokenFin).HasColumnName("token_fin").HasMaxLength(4).IsRequired();
        builder.Property(c => c.VerificadoEn).HasColumnName("verificado_en").IsRequired();
        builder.Property(c => c.ActualizadoPor).HasColumnName("actualizado_por").IsRequired();
        builder.Property(c => c.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        builder.HasOne<Institucion>().WithMany().HasForeignKey(c => c.InstitucionId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => c.InstitucionId).IsUnique().HasDatabaseName("ux_credenciales_pago_institucion");
    }
}
