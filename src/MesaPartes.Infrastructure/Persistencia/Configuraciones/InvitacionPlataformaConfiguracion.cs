using MesaPartes.Domain.Invitaciones;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MesaPartes.Infrastructure.Persistencia.Configuraciones;

/// <summary>
/// Configuración de la tabla de plataforma <c>invitaciones_plataforma</c> (T065, <c>data-model.md</c>, FR-044, P026). Sin
/// <c>institucion_id</c>. Nombres y correo son <c>bytea</c> cifrados con la clave de plataforma; el token es un hash único.
/// </summary>
public sealed class InvitacionPlataformaConfiguracion : IEntityTypeConfiguration<InvitacionPlataforma>
{
    public void Configure(EntityTypeBuilder<InvitacionPlataforma> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("invitaciones_plataforma");
        builder.HasKey(i => i.Id);

        builder.Ignore(i => i.NombresEnClaro);
        builder.Ignore(i => i.CorreoEnClaro);

        builder.Property(i => i.Nombres).HasColumnName("nombres").IsRequired();
        builder.Property(i => i.Correo).HasColumnName("correo").IsRequired();
        builder.Property(i => i.CorreoIdx).HasColumnName("correo_idx").HasMaxLength(64).IsRequired();
        builder.Property(i => i.TokenHash).HasColumnName("token_hash").HasMaxLength(64).IsRequired();
        builder.Property(i => i.ExpiraEn).HasColumnName("expira_en").IsRequired();
        builder.Property(i => i.UsadaEn).HasColumnName("usada_en");
        builder.Property(i => i.UsuarioId).HasColumnName("usuario_id");
        builder.Property(i => i.CreadaEn).HasColumnName("creada_en").IsRequired();

        builder.HasOne<Usuario>()
            .WithMany()
            .HasForeignKey(i => i.UsuarioId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(i => i.TokenHash).IsUnique().HasDatabaseName("ux_invitaciones_plataforma_token");
        builder.HasIndex(i => i.CorreoIdx).HasDatabaseName("ix_invitaciones_plataforma_correo");
    }
}
