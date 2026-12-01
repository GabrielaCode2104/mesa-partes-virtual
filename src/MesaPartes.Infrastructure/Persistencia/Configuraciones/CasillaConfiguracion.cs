using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Configuraciones;

/// <summary>Tabla <c>casillas</c> (T094, <c>data-model.md</c> «casillas», FR-014, FR-016, FR-017): una por cuenta e institución.</summary>
public sealed class CasillaConfiguracion : IEntityTypeConfiguration<Casilla>
{
    public void Configure(EntityTypeBuilder<Casilla> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("casillas", tabla =>
            tabla.HasCheckConstraint("ck_casillas_estado", $"estado IN ('{Casilla.EstadoActiva}', '{Casilla.EstadoCerrada}')"));
        builder.HasKey(c => c.Id);
        builder.Property(c => c.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(c => c.UsuarioId).HasColumnName("usuario_id").IsRequired();
        builder.Property(c => c.Estado).HasColumnName("estado").HasMaxLength(10).IsRequired();
        builder.Property(c => c.ActivadaEn).HasColumnName("activada_en").IsRequired();

        builder.HasOne<Institucion>().WithMany().HasForeignKey(c => c.InstitucionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Usuario>().WithMany().HasForeignKey(c => c.UsuarioId).OnDelete(DeleteBehavior.Restrict);

        // Una única casilla por persona (FR-014): también frena un envío doble simultáneo.
        builder.HasIndex(c => c.UsuarioId).IsUnique().HasDatabaseName("ux_casillas_usuario");
        builder.HasIndex(c => c.InstitucionId).HasDatabaseName("ix_casillas_institucion");
    }
}
