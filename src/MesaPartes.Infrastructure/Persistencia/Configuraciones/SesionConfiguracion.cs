using MesaPartes.Domain.Instituciones;
using MesaPartes.Infrastructure.Identidad;
using MesaPartes.Infrastructure.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Configuraciones;

/// <summary>
/// Configuración de la tabla <c>sesiones</c> (T036, <c>data-model.md</c> «sesiones», R-03). Institución nula solo para
/// el superadministrador (ámbito de plataforma). Se revocan en bloque por usuario o por institución, de ahí sus índices.
/// </summary>
public sealed class SesionConfiguracion : IEntityTypeConfiguration<Sesion>
{
    public void Configure(EntityTypeBuilder<Sesion> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("sesiones", tabla =>
        {
            tabla.HasCheckConstraint(
                "ck_sesiones_estado",
                $"estado IN ('{Sesion.EstadoPendienteSegundoFactor}', '{Sesion.EstadoPendienteConfigurar}', " +
                $"'{Sesion.EstadoActiva}', '{Sesion.EstadoRevocada}')");
            tabla.HasCheckConstraint("ck_sesiones_revocada", $"(estado = '{Sesion.EstadoRevocada}') = (revocada_en IS NOT NULL)");
            tabla.HasCheckConstraint("ck_sesiones_vigencias", "expira_absoluta >= creada_en");
        });

        builder.HasKey(s => s.Id);

        builder.Property(s => s.InstitucionId).HasColumnName("institucion_id");
        builder.Property(s => s.UsuarioId).HasColumnName("usuario_id").IsRequired();
        builder.Property(s => s.Rol).HasColumnName("rol").HasMaxLength(30).IsRequired();
        builder.Property(s => s.TokenHash).HasColumnName("token_hash").HasMaxLength(64).IsRequired();
        builder.Property(s => s.Estado).HasColumnName("estado").HasMaxLength(24).IsRequired();
        builder.Property(s => s.CreadaEn).HasColumnName("creada_en").IsRequired();
        builder.Property(s => s.UltimoUso).HasColumnName("ultimo_uso").IsRequired();
        builder.Property(s => s.ExpiraInactividad).HasColumnName("expira_inactividad").IsRequired();
        builder.Property(s => s.ExpiraAbsoluta).HasColumnName("expira_absoluta").IsRequired();
        builder.Property(s => s.RevocadaEn).HasColumnName("revocada_en");
        builder.Property(s => s.MotivoRevocacion).HasColumnName("motivo_revocacion").HasMaxLength(100);

        builder.HasOne<Institucion>()
            .WithMany()
            .HasForeignKey(s => s.InstitucionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Usuario>()
            .WithMany()
            .HasForeignKey(s => s.UsuarioId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(s => new { s.UsuarioId, s.Estado }).HasDatabaseName("ix_sesiones_usuario_estado");
        builder.HasIndex(s => new { s.InstitucionId, s.Estado }).HasDatabaseName("ix_sesiones_institucion_estado");
    }
}
