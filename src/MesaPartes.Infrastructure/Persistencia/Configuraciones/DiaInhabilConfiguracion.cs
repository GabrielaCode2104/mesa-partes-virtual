using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Instituciones;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Configuraciones;

/// <summary>
/// Configuración de la tabla <c>dias_inhabiles</c> (T122, <c>data-model.md</c> «dias_inhabiles», FR-031): fechas sin atención,
/// únicas por institución y fecha. Que la fecha no sea pasada lo valida el dominio con el día actual de America/Lima (R-18).
/// </summary>
public sealed class DiaInhabilConfiguracion : IEntityTypeConfiguration<DiaInhabil>
{
    public void Configure(EntityTypeBuilder<DiaInhabil> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("dias_inhabiles");
        builder.HasKey(d => d.Id);

        builder.Property(d => d.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(d => d.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(d => d.Motivo).HasColumnName("motivo").HasMaxLength(DiaInhabil.MotivoMaximo).IsRequired();

        builder.HasOne<Institucion>()
            .WithMany()
            .HasForeignKey(d => d.InstitucionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(d => new { d.InstitucionId, d.Fecha }).IsUnique().HasDatabaseName("ux_dias_inhabiles_institucion_fecha");
    }
}
