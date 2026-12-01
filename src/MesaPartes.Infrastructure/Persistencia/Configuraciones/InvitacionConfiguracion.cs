using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Invitaciones;
using MesaPartes.Domain.Verificacion;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Configuraciones;

/// <summary>
/// Configuración de la tabla <c>invitaciones</c> (T037, <c>data-model.md</c> «invitaciones», FR-001, FR-028, FR-048).
/// Nombres y correo son <c>bytea</c> cifrados (T043 conecta el cifrado) y el token solo existe como hash único.
/// <c>area_id</c> no tiene clave foránea todavía: la tabla <c>areas</c> llega con la historia 5, que agrega la
/// relación. Declara también la clave foránea de <c>codigos_verificacion.invitacion_id</c> (T036).
/// </summary>
public sealed class InvitacionConfiguracion : IEntityTypeConfiguration<Invitacion>
{
    public void Configure(EntityTypeBuilder<Invitacion> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("invitaciones", tabla =>
        {
            tabla.HasCheckConstraint(
                "ck_invitaciones_rol",
                $"rol IN ('{Invitacion.RolMesaPartes}', '{Invitacion.RolResponsableArea}', '{Invitacion.RolDirector}', " +
                $"'{Invitacion.RolAdministradorInstitucion}')");
            tabla.HasCheckConstraint(
                "ck_invitaciones_area_responsable", $"rol <> '{Invitacion.RolResponsableArea}' OR area_id IS NOT NULL");
        });

        builder.HasKey(i => i.Id);

        // Los textos en claro nunca llegan a la base: viven solo en memoria (T043).
        builder.Ignore(i => i.NombresEnClaro);
        builder.Ignore(i => i.CorreoEnClaro);

        builder.Property(i => i.InstitucionId).HasColumnName("institucion_id").IsRequired();
        builder.Property(i => i.UsuarioId).HasColumnName("usuario_id");
        builder.Property(i => i.Nombres).HasColumnName("nombres").IsRequired();
        builder.Property(i => i.Correo).HasColumnName("correo").IsRequired();
        builder.Property(i => i.CorreoIdx).HasColumnName("correo_idx").HasMaxLength(64).IsRequired();
        builder.Property(i => i.Rol).HasColumnName("rol").HasMaxLength(25).IsRequired();
        builder.Property(i => i.AreaId).HasColumnName("area_id");
        builder.Property(i => i.TokenHash).HasColumnName("token_hash").HasMaxLength(128).IsRequired();
        builder.Property(i => i.ExpiraEn).HasColumnName("expira_en").IsRequired();
        builder.Property(i => i.UsadaEn).HasColumnName("usada_en");
        builder.Property(i => i.CreadaPor).HasColumnName("creada_por").IsRequired();

        builder.HasOne<Institucion>()
            .WithMany()
            .HasForeignKey(i => i.InstitucionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Usuario>()
            .WithMany()
            .HasForeignKey(i => i.UsuarioId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Usuario>()
            .WithMany()
            .HasForeignKey(i => i.CreadaPor)
            .OnDelete(DeleteBehavior.Restrict);

        // Los códigos de verificación de la activación (T036) pertenecen a la invitación.
        builder.HasMany<CodigoVerificacion>()
            .WithOne()
            .HasForeignKey(c => c.InvitacionId)
            .OnDelete(DeleteBehavior.Cascade);

        // El token se busca por su hash y no se repite.
        builder.HasIndex(i => i.TokenHash).IsUnique().HasDatabaseName("ux_invitaciones_token_hash");
        builder.HasIndex(i => new { i.InstitucionId, i.CorreoIdx }).HasDatabaseName("ix_invitaciones_institucion_correo");
    }
}
