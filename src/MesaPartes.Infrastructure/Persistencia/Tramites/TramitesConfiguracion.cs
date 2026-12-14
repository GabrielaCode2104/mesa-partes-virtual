using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Tramites;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Tramites;

/// <summary>
/// Tabla <c>tramites</c> (FR-201 a FR-204, FR-253, FR-260). El nombre único sin distinguir mayúsculas por institución y las claves
/// foráneas compuestas con <c>institucion_id</c> (área y trámite de la misma institución) las crea la migración con SQL, porque EF
/// no declara índices de expresión ni claves compuestas hacia claves alternas de otro módulo.
/// </summary>
public sealed class TramiteConfiguracion : IEntityTypeConfiguration<Tramite>
{
    public void Configure(EntityTypeBuilder<Tramite> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("tramites", tabla =>
        {
            tabla.HasCheckConstraint("ck_tramites_costo", "costo >= 0");
            tabla.HasCheckConstraint("ck_tramites_plazo", "plazo_dias_habiles > 0");
            tabla.HasCheckConstraint("ck_tramites_version", "version >= 1");
        });
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();

        builder.Property(t => t.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(t => t.Nombre).HasColumnName("nombre").HasMaxLength(Tramite.NombreMaximo).IsRequired();
        builder.Property(t => t.Descripcion).HasColumnName("descripcion").HasMaxLength(Tramite.DescripcionMaxima).IsRequired();
        builder.Property(t => t.Costo).HasColumnName("costo").HasColumnType("numeric(10,2)")
            .HasConversion(d => d.Monto, monto => Dinero.Crear(monto).Valor).IsRequired();
        builder.Property(t => t.PlazoDiasHabiles).HasColumnName("plazo_dias_habiles").IsRequired();
        builder.Property(t => t.AreaId).HasColumnName("area_id").IsRequired();
        builder.Property(t => t.Activo).HasColumnName("activo").IsRequired();
        builder.Property(t => t.Version).HasColumnName("version").IsRequired();
        builder.Ignore(t => t.EsGratuito);

        builder.HasOne<Institucion>().WithMany().HasForeignKey(t => t.InstitucionId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(t => t.Requisitos).WithOne().HasForeignKey(r => r.TramiteId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(t => t.Requisitos).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(t => t.Ruta).WithOne().HasForeignKey(p => p.TramiteId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(t => t.Ruta).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(t => new { t.InstitucionId, t.Activo }).HasDatabaseName("ix_tramites_institucion_activo");
    }
}

/// <summary>Tabla <c>requisitos_tramite</c> (FR-202, FR-270).</summary>
public sealed class RequisitoConfiguracion : IEntityTypeConfiguration<Requisito>
{
    public void Configure(EntityTypeBuilder<Requisito> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("requisitos_tramite", tabla =>
        {
            tabla.HasCheckConstraint("ck_requisitos_modalidad", "modalidad IN ('adjuntar', 'declarar')");
            tabla.HasCheckConstraint("ck_requisitos_condicion", "condicion IN ('siempre', 'representante_no_padre_madre')");
        });
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();

        builder.Property(r => r.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(r => r.TramiteId).HasColumnName("tramite_id").IsRequired();
        builder.Property(r => r.Orden).HasColumnName("orden").IsRequired();
        builder.Property(r => r.Texto).HasColumnName("texto").HasMaxLength(Tramite.RequisitoMaximo).IsRequired();
        builder.Property(r => r.Obligatorio).HasColumnName("obligatorio").IsRequired();
        builder.Property(r => r.Modalidad).HasColumnName("modalidad").HasMaxLength(20).IsRequired();
        builder.Property(r => r.NombreDocumento).HasColumnName("nombre_documento").HasMaxLength(Tramite.NombreDeDocumentoMaximo);
        builder.Property(r => r.Condicion).HasColumnName("condicion").HasMaxLength(40).IsRequired();

        builder.HasIndex(r => new { r.TramiteId, r.Orden }).IsUnique().HasDatabaseName("ux_requisitos_tramite_orden");
    }
}

/// <summary>Tabla <c>pasos_ruta</c> (FR-204, FR-235).</summary>
public sealed class PasoDeRutaConfiguracion : IEntityTypeConfiguration<PasoDeRuta>
{
    public void Configure(EntityTypeBuilder<PasoDeRuta> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("pasos_ruta", tabla =>
            tabla.HasCheckConstraint("ck_pasos_ruta_accion", "accion IN ('revisar_requisitos', 'revisar_visto_bueno', 'aprobar_firmar', 'notificar')"));
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();

        builder.Property(p => p.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(p => p.TramiteId).HasColumnName("tramite_id").IsRequired();
        builder.Property(p => p.Orden).HasColumnName("orden").IsRequired();
        builder.Property(p => p.AreaId).HasColumnName("area_id").IsRequired();
        builder.Property(p => p.Accion).HasColumnName("accion").HasMaxLength(30).IsRequired();

        builder.HasIndex(p => new { p.TramiteId, p.Orden }).IsUnique().HasDatabaseName("ux_pasos_ruta_tramite_orden");
    }
}

/// <summary>Tabla <c>configuracion_tramites</c>: una fila por institución (PA-01, FR-256).</summary>
public sealed class ConfiguracionDeTramitesConfiguracion : IEntityTypeConfiguration<ConfiguracionDeTramitesInstitucion>
{
    public void Configure(EntityTypeBuilder<ConfiguracionDeTramitesInstitucion> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("configuracion_tramites", tabla =>
        {
            tabla.HasCheckConstraint("ck_configuracion_tramites_subsanacion", "plazo_subsanacion_dias BETWEEN 1 AND 10");
            tabla.HasCheckConstraint("ck_configuracion_tramites_umbral", "umbral_por_vencer_dias BETWEEN 0 AND 10");
        });
        builder.HasKey(c => c.InstitucionId);
        builder.Property(c => c.InstitucionId).HasColumnName("institucion_id").ValueGeneratedNever();
        builder.Property(c => c.PlazoSubsanacionDias).HasColumnName("plazo_subsanacion_dias").IsRequired();
        builder.Property(c => c.UmbralPorVencerDias).HasColumnName("umbral_por_vencer_dias").IsRequired();

        builder.HasOne<Institucion>().WithMany().HasForeignKey(c => c.InstitucionId).OnDelete(DeleteBehavior.Restrict);
    }
}
