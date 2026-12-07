using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Notificaciones;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Expedientes;

/// <summary>
/// Tabla <c>notificaciones_casilla</c> (T407; FR-248 a FR-251, FR-294; data-model.md <c>notificaciones_casilla.*</c>). La de tipo
/// <c>observacion</c> lleva su observación, y solo ella; hay una notificación por observación. Las claves foráneas compuestas con
/// <c>institucion_id</c> hacia casillas, expedientes y observaciones y la RLS forzada las crea la migración con SQL. No es de solo
/// inserción: la primera lectura se guarda al abrirla.
/// </summary>
public sealed class NotificacionDeCasillaConfiguracion : IEntityTypeConfiguration<NotificacionDeCasilla>
{
    private const string Avisos = $"('{EstadoDeAviso.Pendiente}', '{EstadoDeAviso.Enviado}', '{EstadoDeAviso.Fallido}')";

    public void Configure(EntityTypeBuilder<NotificacionDeCasilla> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("notificaciones_casilla", tabla =>
        {
            tabla.HasCheckConstraint(
                "ck_notificaciones_casilla_tipo",
                $"tipo IN ('{TipoDeNotificacion.Respuesta}', '{TipoDeNotificacion.Aviso}', '{TipoDeNotificacion.Observacion}')");
            tabla.HasCheckConstraint(
                "ck_notificaciones_casilla_observacion",
                $"(tipo = '{TipoDeNotificacion.Observacion}') = (observacion_id IS NOT NULL)");
            tabla.HasCheckConstraint("ck_notificaciones_casilla_aviso_correo", $"aviso_correo IN {Avisos}");
            tabla.HasCheckConstraint("ck_notificaciones_casilla_aviso_sms", $"aviso_sms IN {Avisos}");
            tabla.HasCheckConstraint("ck_notificaciones_casilla_efecto", "surte_efecto_en >= depositada_en");
        });
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Id).ValueGeneratedNever();

        builder.Property(n => n.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(n => n.ExpedienteId).HasColumnName("expediente_id").IsRequired();
        builder.Property(n => n.CasillaId).HasColumnName("casilla_id").IsRequired();
        builder.Property(n => n.Tipo).HasColumnName("tipo").HasMaxLength(20).IsRequired();
        builder.Property(n => n.Titulo).HasColumnName("titulo").HasMaxLength(200).IsRequired();
        builder.Property(n => n.AdjuntoId).HasColumnName("adjunto_id");
        builder.Property(n => n.ObservacionId).HasColumnName("observacion_id");
        builder.Property(n => n.DepositadaEn).HasColumnName("depositada_en").IsRequired();
        builder.Property(n => n.SurteEfectoEn).HasColumnName("surte_efecto_en").IsRequired();
        builder.Property(n => n.PrimeraLecturaEn).HasColumnName("primera_lectura_en");
        builder.Property(n => n.PlazoConfirmacionHasta).HasColumnName("plazo_confirmacion_hasta");
        builder.Property(n => n.AvisoCorreo).HasColumnName("aviso_correo").HasMaxLength(20).IsRequired();
        builder.Property(n => n.AvisoSms).HasColumnName("aviso_sms").HasMaxLength(20).IsRequired();

        // Enmienda 23: los mensajes de los avisos reemplazan a aviso_correo y aviso_sms con la migración de T444; hasta entonces
        // no se guardan.
        builder.Ignore(n => n.MensajeCorreoId);
        builder.Ignore(n => n.MensajeSmsId);

        builder.HasOne<Institucion>().WithMany().HasForeignKey(n => n.InstitucionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Expediente>().WithMany().HasForeignKey(n => n.ExpedienteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Casilla>().WithMany().HasForeignKey(n => n.CasillaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Observacion>().WithMany().HasForeignKey(n => n.ObservacionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Adjunto>().WithMany().HasForeignKey(n => n.AdjuntoId).OnDelete(DeleteBehavior.Restrict);

        // La lista de la casilla, de la más reciente a la más antigua (data-model.md, enmienda 20).
        builder.HasIndex(n => new { n.InstitucionId, n.CasillaId, n.DepositadaEn })
            .IsDescending(false, false, true)
            .HasDatabaseName("ix_notificaciones_casilla_casilla_depositada");
        builder.HasIndex(n => n.ObservacionId).IsUnique()
            .HasFilter("observacion_id IS NOT NULL")
            .HasDatabaseName("ux_notificaciones_casilla_observacion");
        builder.HasIndex(n => n.ExpedienteId).HasDatabaseName("ix_notificaciones_casilla_expediente");
    }
}
