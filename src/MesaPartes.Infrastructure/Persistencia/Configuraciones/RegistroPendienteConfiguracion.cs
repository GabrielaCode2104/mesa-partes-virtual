using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Legal;
using MesaPartes.Domain.Verificacion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Configuraciones;

/// <summary>
/// Tabla <c>registros_pendientes</c> (T094, <c>data-model.md</c> «registros_pendientes», FR-007 a FR-013). Los datos son <c>bytea</c>
/// cifrados (T043); el DNI y el correo solo existen como índices ciegos y no se reservan: la unicidad se aplica sobre <c>usuarios</c>.
/// Declara también la clave foránea de <c>codigos_verificacion.registro_pendiente_id</c> (T036).
/// </summary>
public sealed class RegistroPendienteConfiguracion : IEntityTypeConfiguration<RegistroPendiente>
{
    public void Configure(EntityTypeBuilder<RegistroPendiente> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("registros_pendientes");
        builder.HasKey(r => r.Id);
        builder.Ignore(r => r.DatosEnClaro);

        builder.Property(r => r.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(r => r.DniIdx).HasColumnName("dni_idx").HasMaxLength(64).IsRequired();
        builder.Property(r => r.CorreoIdx).HasColumnName("correo_idx").HasMaxLength(64).IsRequired();
        builder.Property(r => r.Datos).HasColumnName("datos").IsRequired();
        builder.Property(r => r.ContrasenaHash).HasColumnName("contrasena_hash").IsRequired();
        builder.Property(r => r.TerminosNotificacionId).HasColumnName("terminos_notificacion_id").IsRequired();
        builder.Property(r => r.DatosPersonalesId).HasColumnName("datos_personales_id").IsRequired();
        builder.Property(r => r.DeclaracionJuradaId).HasColumnName("declaracion_jurada_id").IsRequired();
        builder.Property(r => r.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(r => r.ExpiraEn).HasColumnName("expira_en").IsRequired();

        builder.HasOne<Institucion>().WithMany().HasForeignKey(r => r.InstitucionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TextoLegal>().WithMany().HasForeignKey(r => r.TerminosNotificacionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TextoLegal>().WithMany().HasForeignKey(r => r.DatosPersonalesId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TextoLegal>().WithMany().HasForeignKey(r => r.DeclaracionJuradaId).OnDelete(DeleteBehavior.Restrict);

        // Los códigos de verificación del registro (T036) pertenecen al registro pendiente.
        builder.HasMany<CodigoVerificacion>().WithOne().HasForeignKey(c => c.RegistroPendienteId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(r => new { r.InstitucionId, r.DniIdx }).HasDatabaseName("ix_registros_pendientes_dni");
        builder.HasIndex(r => new { r.InstitucionId, r.CorreoIdx }).HasDatabaseName("ix_registros_pendientes_correo");
        builder.HasIndex(r => r.ExpiraEn).HasDatabaseName("ix_registros_pendientes_expira");
    }
}
