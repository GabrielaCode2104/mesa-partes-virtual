using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Infrastructure.Identidad;
using MesaPartes.Infrastructure.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Configuraciones;

/// <summary>
/// Configuración de la tabla <c>auditoria</c> (T049, <c>data-model.md</c> «auditoria», R-12). El catálogo de acciones y los
/// resultados se imponen también con restricciones <c>CHECK</c>: ni un error de código ni SQL directo pueden guardar una
/// acción fuera del catálogo cerrado.
/// </summary>
public sealed class AuditoriaConfiguracion : IEntityTypeConfiguration<EventoDeAuditoria>
{
    public void Configure(EntityTypeBuilder<EventoDeAuditoria> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("auditoria", tabla =>
        {
            tabla.HasCheckConstraint("ck_auditoria_accion", $"accion IN ({Lista(CatalogoDeAcciones.Todas)})");
            tabla.HasCheckConstraint("ck_auditoria_resultado", $"resultado IN ({Lista(ResultadoDeAuditoria.Todos)})");
        });

        builder.HasKey(e => e.Id);

        builder.Property(e => e.InstitucionId).HasColumnName("institucion_id");
        builder.Property(e => e.OcurrioEn).HasColumnName("ocurrio_en").IsRequired();
        builder.Property(e => e.ActorUsuarioId).HasColumnName("actor_usuario_id");
        builder.Property(e => e.ActorRol).HasColumnName("actor_rol").HasMaxLength(40);
        builder.Property(e => e.Accion).HasColumnName("accion").HasMaxLength(60).IsRequired();
        builder.Property(e => e.EntidadTipo).HasColumnName("entidad_tipo").HasMaxLength(40);
        builder.Property(e => e.EntidadId).HasColumnName("entidad_id");
        builder.Property(e => e.Resultado).HasColumnName("resultado").HasMaxLength(10).IsRequired();
        builder.Property(e => e.Motivo).HasColumnName("motivo").HasMaxLength(200);
        builder.Property(e => e.HuellaOrigen).HasColumnName("huella_origen").HasMaxLength(64);
        builder.Property(e => e.CorrelacionId).HasColumnName("correlacion_id").HasMaxLength(64);

        builder.HasOne<Institucion>()
            .WithMany()
            .HasForeignKey(e => e.InstitucionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Usuario>()
            .WithMany()
            .HasForeignKey(e => e.ActorUsuarioId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => new { e.InstitucionId, e.OcurrioEn }).HasDatabaseName("ix_auditoria_institucion_fecha");
        builder.HasIndex(e => new { e.EntidadTipo, e.EntidadId }).HasDatabaseName("ix_auditoria_entidad");
    }

    private static string Lista(IEnumerable<string> valores) => string.Join(", ", valores.Select(v => $"'{v}'"));
}
