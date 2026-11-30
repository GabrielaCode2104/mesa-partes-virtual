using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MesaPartes.Infrastructure.Persistencia.Configuraciones;

/// <summary>
/// Configuración de la tabla <c>perfiles_personal</c> (T122, <c>data-model.md</c> «perfiles_personal», FR-024, FR-028, FR-029):
/// un único perfil por cuenta, con un rol, a lo sumo un área (obligatoria para el responsable de área) y un estado
/// (<c>invitado</c>, <c>activo</c>, <c>de_baja</c>).
/// </summary>
public sealed class PerfilPersonalConfiguracion : IEntityTypeConfiguration<PerfilPersonal>
{
    private static readonly ValueConverter<EstadoDePerfil, string> ConversorDeEstado = new(
        estado => estado == EstadoDePerfil.DeBaja ? "de_baja" : estado == EstadoDePerfil.Activo ? "activo" : "invitado",
        texto => texto == "de_baja" ? EstadoDePerfil.DeBaja : texto == "activo" ? EstadoDePerfil.Activo : EstadoDePerfil.Invitado);

    public void Configure(EntityTypeBuilder<PerfilPersonal> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("perfiles_personal", tabla =>
        {
            tabla.HasCheckConstraint(
                "ck_perfiles_personal_rol",
                $"rol IN ('{Roles.MesaDePartes}', '{Roles.ResponsableDeArea}', '{Roles.Director}', '{Roles.AdministradorDeInstitucion}')");
            tabla.HasCheckConstraint("ck_perfiles_personal_estado", "estado IN ('invitado', 'activo', 'de_baja')");
            tabla.HasCheckConstraint(
                "ck_perfiles_personal_area_responsable", $"rol <> '{Roles.ResponsableDeArea}' OR area_id IS NOT NULL");
        });

        builder.HasKey(p => p.Id);
        builder.Ignore(p => p.PuedeIniciarSesion);

        builder.Property(p => p.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(p => p.UsuarioId).HasColumnName("usuario_id").IsRequired();
        builder.Property(p => p.Rol).HasColumnName("rol").HasMaxLength(25).IsRequired();
        builder.Property(p => p.AreaId).HasColumnName("area_id");
        builder.Property(p => p.Estado).HasColumnName("estado").HasMaxLength(10).HasConversion(ConversorDeEstado).IsRequired();

        builder.HasOne<Institucion>()
            .WithMany()
            .HasForeignKey(p => p.InstitucionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Usuario>()
            .WithMany()
            .HasForeignKey(p => p.UsuarioId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Area>()
            .WithMany()
            .HasForeignKey(p => p.AreaId)
            .OnDelete(DeleteBehavior.Restrict);

        // Una cuenta tiene un único perfil de personal.
        builder.HasIndex(p => p.UsuarioId).IsUnique().HasDatabaseName("ux_perfiles_personal_usuario");
        builder.HasIndex(p => p.InstitucionId).HasDatabaseName("ix_perfiles_personal_institucion");
    }
}
