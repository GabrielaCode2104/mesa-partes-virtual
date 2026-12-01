using MesaPartes.Domain.Instituciones;
using MesaPartes.Infrastructure.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Configuraciones;

/// <summary>
/// Configuración de la tabla <c>mensajes_salientes</c> (T036, <c>data-model.md</c> «mensajes_salientes», R-08).
/// Destinatario y parámetros son <c>bytea</c> cifrados (T043 conecta el cifrado); los parámetros admiten nulo porque
/// se purgan a los 30 días (R-21).
/// </summary>
public sealed class MensajeSalienteConfiguracion : IEntityTypeConfiguration<MensajeSaliente>
{
    public void Configure(EntityTypeBuilder<MensajeSaliente> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("mensajes_salientes", tabla =>
        {
            tabla.HasCheckConstraint(
                "ck_mensajes_salientes_canal", $"canal IN ('{MensajeSaliente.CanalCorreo}', '{MensajeSaliente.CanalSms}')");
            tabla.HasCheckConstraint(
                "ck_mensajes_salientes_estado",
                $"estado IN ('{MensajeSaliente.EstadoPendiente}', '{MensajeSaliente.EstadoEnviado}', '{MensajeSaliente.EstadoFallido}')");
            tabla.HasCheckConstraint("ck_mensajes_salientes_intentos", "intentos >= 0");
            tabla.HasCheckConstraint(
                "ck_mensajes_salientes_enviado", $"(estado = '{MensajeSaliente.EstadoEnviado}') = (enviado_en IS NOT NULL)");
        });

        builder.HasKey(m => m.Id);

        // Los textos en claro nunca llegan a la base: viven solo en memoria (T043).
        builder.Ignore(m => m.DestinatarioEnClaro);
        builder.Ignore(m => m.ParametrosEnClaro);

        builder.Property(m => m.InstitucionId).HasColumnName("institucion_id");
        builder.Property(m => m.Canal).HasColumnName("canal").HasMaxLength(6).IsRequired();
        builder.Property(m => m.Plantilla).HasColumnName("plantilla").HasMaxLength(60).IsRequired();
        builder.Property(m => m.Destinatario).HasColumnName("destinatario").IsRequired();
        builder.Property(m => m.Parametros).HasColumnName("parametros");
        builder.Property(m => m.Estado).HasColumnName("estado").HasMaxLength(10).IsRequired();
        builder.Property(m => m.Intentos).HasColumnName("intentos").IsRequired();
        builder.Property(m => m.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(m => m.EnviadoEn).HasColumnName("enviado_en");
        builder.Property(m => m.PublicadoEn).HasColumnName("publicado_en");

        builder.HasOne<Institucion>()
            .WithMany()
            .HasForeignKey(m => m.InstitucionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(m => new { m.Estado, m.CreadoEn }).HasDatabaseName("ix_mensajes_salientes_estado_creado_en");
    }
}
