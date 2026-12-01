using MesaPartes.Domain.Legal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Configuraciones;

/// <summary>
/// Configuración de la tabla <c>textos_legales</c> (T034, FR-015): un texto legal único por tipo y versión. Tabla de
/// plataforma común a todas las instituciones, sin <c>institucion_id</c> ni filtro global.
/// </summary>
public sealed class TextoLegalConfiguracion : IEntityTypeConfiguration<TextoLegal>
{
    public void Configure(EntityTypeBuilder<TextoLegal> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("textos_legales", tabla =>
        {
            tabla.HasCheckConstraint(
                "ck_textos_legales_tipo",
                $"tipo IN ('{TextoLegal.TipoTerminosNotificacion}', '{TextoLegal.TipoDatosPersonales}', '{TextoLegal.TipoDeclaracionJurada}')");
            tabla.HasCheckConstraint("ck_textos_legales_version", "version >= 1");
        });

        builder.HasKey(t => t.Id);

        builder.Property(t => t.Tipo).HasMaxLength(30).IsRequired();
        builder.Property(t => t.Version).IsRequired();
        builder.Property(t => t.Titulo).HasMaxLength(200).IsRequired();
        builder.Property(t => t.Contenido).IsRequired();
        builder.Property(t => t.ContenidoHash).HasColumnName("contenido_hash").HasMaxLength(128).IsRequired();
        builder.Property(t => t.VigenteDesde).HasColumnName("vigente_desde").IsRequired();

        builder.HasIndex(t => new { t.Tipo, t.Version }).IsUnique().HasDatabaseName("ux_textos_legales_tipo_version");
    }
}
