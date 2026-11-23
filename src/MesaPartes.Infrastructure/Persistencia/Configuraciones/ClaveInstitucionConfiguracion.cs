using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Seguridad;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Configuraciones;

/// <summary>
/// Configuración de la tabla <c>claves_institucion</c> (T034, FR-034, R-05): clave primaria
/// <c>(institucion_id, version)</c> y una sola versión activa por institución mediante un índice único parcial.
/// Tabla de plataforma: sin filtro global; su acceso lo restringen el rol propio del servicio de cifrado y las políticas
/// de T038.
/// </summary>
public sealed class ClaveInstitucionConfiguracion : IEntityTypeConfiguration<ClaveInstitucion>
{
    public void Configure(EntityTypeBuilder<ClaveInstitucion> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("claves_institucion", tabla =>
        {
            tabla.HasCheckConstraint("ck_claves_institucion_version", "version >= 1");
            tabla.HasCheckConstraint("ck_claves_institucion_retirada", "NOT (es_activa AND retirada_en IS NOT NULL)");
        });

        builder.HasKey(c => new { c.InstitucionPropietariaId, c.Version });

        builder.Property(c => c.InstitucionPropietariaId).HasColumnName("institucion_id");
        builder.Property(c => c.Version).HasColumnName("version").ValueGeneratedNever();
        builder.Property(c => c.EsActiva).HasColumnName("es_activa").IsRequired();
        builder.Property(c => c.DekEnvuelta).HasColumnName("dek_envuelta").IsRequired();
        builder.Property(c => c.ClaveIndiceEnvuelta).HasColumnName("clave_indice_envuelta").IsRequired();
        builder.Property(c => c.CreadaEn).HasColumnName("creada_en").IsRequired();
        builder.Property(c => c.RetiradaEn).HasColumnName("retirada_en");

        builder.HasOne<Institucion>()
            .WithMany()
            .HasForeignKey(c => c.InstitucionPropietariaId)
            .OnDelete(DeleteBehavior.Restrict);

        // Una sola versión activa por institución.
        builder.HasIndex(c => c.InstitucionPropietariaId)
            .IsUnique()
            .HasFilter("es_activa")
            .HasDatabaseName("ux_claves_institucion_activa");
    }
}
