using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Legal;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Configuraciones;

/// <summary>
/// Tabla <c>aceptaciones</c> (T094, <c>data-model.md</c> «aceptaciones», FR-015): una fila por texto legal aceptado, con la versión
/// exacta y el instante. Es de solo inserción (la política RLS no permite actualizar ni borrar).
/// </summary>
public sealed class AceptacionConfiguracion : IEntityTypeConfiguration<Aceptacion>
{
    public void Configure(EntityTypeBuilder<Aceptacion> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("aceptaciones");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(a => a.UsuarioId).HasColumnName("usuario_id").IsRequired();
        builder.Property(a => a.TextoLegalId).HasColumnName("texto_legal_id").IsRequired();
        builder.Property(a => a.AceptadaEn).HasColumnName("aceptada_en").IsRequired();

        builder.HasOne<Institucion>().WithMany().HasForeignKey(a => a.InstitucionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Usuario>().WithMany().HasForeignKey(a => a.UsuarioId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TextoLegal>().WithMany().HasForeignKey(a => a.TextoLegalId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => new { a.UsuarioId, a.TextoLegalId }).IsUnique().HasDatabaseName("ux_aceptaciones_usuario_texto");
    }
}
