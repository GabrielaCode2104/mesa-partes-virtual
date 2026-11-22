using MesaPartes.Infrastructure.Cifrado;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Contexto de Identity de la prueba de concepto (T026). Sin <c>Email</c> ni <c>PhoneNumber</c> de Identity; el
/// nombre de usuario normalizado es <c>dni_idx</c>. Se retiran los índices únicos globales de Identity y se
/// reemplazan por índices únicos compuestos por institución, más índices parciales para las cuentas sin institución
/// (PostgreSQL trata los nulos como distintos y no se usa <c>NULLS NOT DISTINCT</c>; R-04).
/// </summary>
public class IdentidadDbContext(DbContextOptions<IdentidadDbContext> opciones, ProtectorDeDatos protector)
    : IdentityDbContext<Usuario, IdentityRole<Guid>, Guid>(opciones)
{
    /// <summary>Protector de la solicitud actual: los interceptores (singleton) lo toman del contexto en uso.</summary>
    public ProtectorDeDatos Protector { get; } = protector;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        var usuario = builder.Entity<Usuario>();

        // Identity no guarda el correo ni el celular, y el nombre de usuario comparte columna con dni_idx.
        usuario.Ignore(u => u.UserName);
        usuario.Ignore(u => u.Email);
        usuario.Ignore(u => u.NormalizedEmail);
        usuario.Ignore(u => u.EmailConfirmed);
        usuario.Ignore(u => u.PhoneNumber);
        usuario.Ignore(u => u.PhoneNumberConfirmed);

        // Se retira el índice único global de Identity sobre el nombre de usuario normalizado.
        foreach (var indice in usuario.Metadata.GetIndexes()
                     .Where(i => i.Properties.Count == 1 && i.Properties[0].Name == nameof(Usuario.NormalizedUserName))
                     .ToList())
        {
            usuario.Metadata.RemoveIndex(indice);
        }

        usuario.Property(u => u.InstitucionId).HasColumnName("institucion_id");
        usuario.Property(u => u.NormalizedUserName).HasColumnName("dni_idx");
        usuario.Property(u => u.CorreoIdx).HasColumnName("correo_idx");
        usuario.Property(u => u.DniCifrado).HasColumnName("dni");
        usuario.Property(u => u.CorreoCifrado).HasColumnName("correo");
        usuario.Property(u => u.CelularCifrado).HasColumnName("celular");
        usuario.Property(u => u.NombresCifrado).HasColumnName("nombres");
        usuario.Property(u => u.ClaveAutenticadorCifrada).HasColumnName("clave_autenticador");

        usuario.HasIndex(u => new { u.InstitucionId, u.NormalizedUserName })
            .IsUnique().HasFilter("institucion_id IS NOT NULL").HasDatabaseName("ux_usuarios_institucion_dni");
        usuario.HasIndex(u => u.NormalizedUserName)
            .IsUnique().HasFilter("institucion_id IS NULL").HasDatabaseName("ux_usuarios_plataforma_dni");

        usuario.HasIndex(u => new { u.InstitucionId, u.CorreoIdx })
            .IsUnique().HasFilter("institucion_id IS NOT NULL").HasDatabaseName("ux_usuarios_institucion_correo");
        usuario.HasIndex(u => u.CorreoIdx)
            .IsUnique().HasFilter("institucion_id IS NULL").HasDatabaseName("ux_usuarios_plataforma_correo");
    }
}
