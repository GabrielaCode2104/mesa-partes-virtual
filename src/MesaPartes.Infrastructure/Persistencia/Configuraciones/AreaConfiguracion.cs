using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Instituciones;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Configuraciones;

/// <summary>
/// Configuración de la tabla <c>areas</c> (T122, <c>data-model.md</c> «areas», FR-027). El nombre es único por institución sin
/// distinguir mayúsculas: el índice único sobre <c>lower(nombre)</c> lo crea la migración con SQL, porque EF no declara índices de
/// expresión. Las áreas se desactivan, no se borran.
/// </summary>
public sealed class AreaConfiguracion : IEntityTypeConfiguration<Area>
{
    public void Configure(EntityTypeBuilder<Area> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("areas");
        builder.HasKey(a => a.Id);

        builder.Property(a => a.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(a => a.Nombre).HasColumnName("nombre").HasMaxLength(Area.NombreMaximo).IsRequired();
        builder.Property(a => a.Descripcion).HasColumnName("descripcion").HasMaxLength(Area.DescripcionMaxima);
        builder.Property(a => a.Activa).HasColumnName("activa").IsRequired();

        builder.HasOne<Institucion>()
            .WithMany()
            .HasForeignKey(a => a.InstitucionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => a.InstitucionId).HasDatabaseName("ix_areas_institucion");
    }
}
