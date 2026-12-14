using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Notificaciones;
using MesaPartes.Infrastructure.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Expedientes;

/// <summary>
/// Tabla <c>notificaciones_casilla</c> (T407; FR-248 a FR-251, FR-294; data-model.md <c>notificaciones_casilla.*</c>). La de tipo
/// <c>observacion</c> lleva su observación, y solo ella; hay una notificación por observación. Con la enmienda 23 (T444) la de tipo
/// <c>respuesta</c> lleva el documento firmado, y solo ella; hay una sola notificación de respuesta por expediente (FR-307); y los
/// avisos son los mensajes de la bandeja de salida, de los que se lee su estado sin copias (FR-306). Las claves foráneas compuestas
/// con <c>institucion_id</c> hacia casillas, expedientes, observaciones, adjuntos (del mismo expediente) y mensajes, y la RLS forzada,
/// las crea la migración con SQL. No es de solo inserción: la primera lectura se guarda al abrirla.
/// </summary>
public sealed class NotificacionDeCasillaConfiguracion : IEntityTypeConfiguration<NotificacionDeCasilla>
{
    /// <summary>Índice único parcial de FR-307: una sola notificación de respuesta por expediente.</summary>
    public const string RespuestaUnica = "ux_notificaciones_casilla_respuesta";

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
            tabla.HasCheckConstraint(
                "ck_notificaciones_casilla_adjunto",
                $"(tipo = '{TipoDeNotificacion.Respuesta}') = (adjunto_id IS NOT NULL)");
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
        builder.Property(n => n.MensajeCorreoId).HasColumnName("mensaje_correo_id");
        builder.Property(n => n.MensajeSmsId).HasColumnName("mensaje_sms_id");

        // T496 (FR-316, R-234): el PDF entregable de la respuesta es otro objeto cifrado, con su clave y su huella propias.
        builder.Property(n => n.EntregableClaveObjeto).HasColumnName("entregable_clave_objeto").HasMaxLength(300);
        builder.Property(n => n.EntregableSha256).HasColumnName("entregable_sha256").HasMaxLength(64);

        // Enmienda 23 (FR-306): el estado de los avisos se lee de sus mensajes; las copias aviso_correo y aviso_sms ya no se guardan.
        builder.Ignore(n => n.AvisoCorreo);
        builder.Ignore(n => n.AvisoSms);

        builder.HasOne<Institucion>().WithMany().HasForeignKey(n => n.InstitucionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Expediente>().WithMany().HasForeignKey(n => n.ExpedienteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Casilla>().WithMany().HasForeignKey(n => n.CasillaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Observacion>().WithMany().HasForeignKey(n => n.ObservacionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Adjunto>().WithMany().HasForeignKey(n => n.AdjuntoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MensajeSaliente>().WithMany().HasForeignKey(n => n.MensajeCorreoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MensajeSaliente>().WithMany().HasForeignKey(n => n.MensajeSmsId).OnDelete(DeleteBehavior.Restrict);

        // La lista de la casilla, de la más reciente a la más antigua (data-model.md, enmienda 20).
        builder.HasIndex(n => new { n.InstitucionId, n.CasillaId, n.DepositadaEn })
            .IsDescending(false, false, true)
            .HasDatabaseName("ix_notificaciones_casilla_casilla_depositada");
        builder.HasIndex(n => n.ObservacionId).IsUnique()
            .HasFilter("observacion_id IS NOT NULL")
            .HasDatabaseName("ux_notificaciones_casilla_observacion");
        builder.HasIndex(n => n.ExpedienteId).HasDatabaseName("ix_notificaciones_casilla_expediente");
        builder.HasIndex(n => new { n.InstitucionId, n.ExpedienteId }).IsUnique()
            .HasFilter($"tipo = '{TipoDeNotificacion.Respuesta}'")
            .HasDatabaseName(RespuestaUnica);
    }
}
