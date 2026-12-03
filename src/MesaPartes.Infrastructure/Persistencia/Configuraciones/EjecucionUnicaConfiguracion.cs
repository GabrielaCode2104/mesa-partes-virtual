using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Configuraciones;

/// <summary>
/// Tabla <c>ejecuciones_unicas</c> (T386, enmienda 10, data-model.md <c>ejecuciones_unicas.*</c>, de solo inserción): una fila
/// por institución y tarea que ya corrió. La clave primaria <c>(institucion_id, clave)</c> deja pasar a una sola instancia.
/// </summary>
public sealed class EjecucionUnicaConfiguracion : IEntityTypeConfiguration<EjecucionUnica>
{
    /// <summary>Nombre de la clave primaria, para reconocer el choque de otra instancia.</summary>
    public const string ClavePrimaria = "pk_ejecuciones_unicas";

    public void Configure(EntityTypeBuilder<EjecucionUnica> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("ejecuciones_unicas", tabla => tabla.HasCheckConstraint("ck_ejecuciones_unicas_cantidad", "cantidad >= 0"));
        builder.HasKey(e => new { e.InstitucionId, e.Clave }).HasName(ClavePrimaria);
        builder.Property(e => e.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(e => e.Clave).HasColumnName("clave").HasMaxLength(EjecucionUnica.LongitudMaximaDeLaClave).IsRequired();
        builder.Property(e => e.EjecutadaEn).HasColumnName("ejecutada_en").IsRequired();
        builder.Property(e => e.Cantidad).HasColumnName("cantidad").IsRequired();

        builder.HasOne<Institucion>().WithMany().HasForeignKey(e => e.InstitucionId).OnDelete(DeleteBehavior.Restrict);
    }
}
