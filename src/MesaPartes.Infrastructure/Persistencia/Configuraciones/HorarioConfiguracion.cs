using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Instituciones;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Configuraciones;

/// <summary>
/// Configuración de la tabla <c>horarios_tramos</c> (T122, <c>data-model.md</c> «horarios_tramos», FR-030): tramos de atención por
/// día de la semana (1 lunes a 7 domingo). La base garantiza que el cierre sea posterior a la apertura; la ausencia de tramos
/// superpuestos la valida <c>HorarioDeAtencion</c> y se reemplaza el horario completo en una sola operación.
/// </summary>
public sealed class HorarioConfiguracion : IEntityTypeConfiguration<TramoDeHorario>
{
    public void Configure(EntityTypeBuilder<TramoDeHorario> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("horarios_tramos", tabla =>
        {
            tabla.HasCheckConstraint("ck_horarios_tramos_dia", "dia_semana BETWEEN 1 AND 7");
            tabla.HasCheckConstraint("ck_horarios_tramos_cierre_posterior", "hora_cierre > hora_apertura");
        });

        builder.HasKey(t => t.Id);

        builder.Property(t => t.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(t => t.DiaSemana).HasColumnName("dia_semana").IsRequired();
        builder.Property(t => t.HoraApertura).HasColumnName("hora_apertura").IsRequired();
        builder.Property(t => t.HoraCierre).HasColumnName("hora_cierre").IsRequired();

        builder.HasOne<Institucion>()
            .WithMany()
            .HasForeignKey(t => t.InstitucionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(t => new { t.InstitucionId, t.DiaSemana }).HasDatabaseName("ix_horarios_tramos_institucion_dia");
    }
}
