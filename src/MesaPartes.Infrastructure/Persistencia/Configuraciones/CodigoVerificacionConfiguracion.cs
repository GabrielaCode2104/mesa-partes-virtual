using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Verificacion;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Configuraciones;

/// <summary>
/// Configuración de la tabla <c>codigos_verificacion</c> (T036, <c>data-model.md</c> «codigos_verificacion», R-06).
/// Se guarda el hash, nunca el código. <c>registro_pendiente_id</c> no tiene clave foránea todavía: la tabla
/// <c>registros_pendientes</c> llega con la historia 2 (que agrega la relación). La clave foránea de
/// <c>invitacion_id</c> la declara T037 desde <c>invitaciones</c>.
/// </summary>
public sealed class CodigoVerificacionConfiguracion : IEntityTypeConfiguration<CodigoVerificacion>
{
    public void Configure(EntityTypeBuilder<CodigoVerificacion> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("codigos_verificacion", tabla =>
        {
            tabla.HasCheckConstraint(
                "ck_codigos_verificacion_canal", $"canal IN ('{CodigoVerificacion.CanalCorreo}', '{CodigoVerificacion.CanalSms}')");
            tabla.HasCheckConstraint(
                "ck_codigos_verificacion_proposito",
                $"proposito IN ('{CodigoVerificacion.PropositoRegistro}', '{CodigoVerificacion.PropositoActivacionInvitacion}')");
            tabla.HasCheckConstraint(
                "ck_codigos_verificacion_invitacion",
                $"(proposito = '{CodigoVerificacion.PropositoActivacionInvitacion}') = (invitacion_id IS NOT NULL)");
            tabla.HasCheckConstraint("ck_codigos_verificacion_intentos", "intentos >= 0");
        });

        builder.HasKey(c => c.Id);

        builder.Property(c => c.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(c => c.UsuarioId).HasColumnName("usuario_id");
        builder.Property(c => c.RegistroPendienteId).HasColumnName("registro_pendiente_id");
        builder.Property(c => c.InvitacionId).HasColumnName("invitacion_id");
        builder.Property(c => c.Canal).HasColumnName("canal").HasMaxLength(6).IsRequired();
        builder.Property(c => c.Proposito).HasColumnName("proposito").HasMaxLength(24).IsRequired();
        builder.Property(c => c.CodigoHash).HasColumnName("codigo_hash").HasMaxLength(128).IsRequired();
        builder.Property(c => c.Intentos).HasColumnName("intentos").IsRequired();
        builder.Property(c => c.DestinoIdx).HasColumnName("destino_idx").HasMaxLength(64);
        builder.Property(c => c.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(c => c.ExpiraEn).HasColumnName("expira_en").IsRequired();
        builder.Property(c => c.UsadoEn).HasColumnName("usado_en");

        builder.HasOne<Institucion>()
            .WithMany()
            .HasForeignKey(c => c.InstitucionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Usuario>()
            .WithMany()
            .HasForeignKey(c => c.UsuarioId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(c => new { c.InvitacionId, c.Canal, c.Proposito }).HasDatabaseName("ix_codigos_verificacion_invitacion");
        builder.HasIndex(c => new { c.RegistroPendienteId, c.Canal, c.Proposito }).HasDatabaseName("ix_codigos_verificacion_registro");
        // T055: conteo de envíos por destino y canal en una ventana de tiempo.
        builder.HasIndex(c => new { c.Canal, c.DestinoIdx, c.CreadoEn }).HasDatabaseName("ix_codigos_verificacion_destino");
        builder.HasIndex(c => c.ExpiraEn).HasDatabaseName("ix_codigos_verificacion_expira_en");
    }
}
