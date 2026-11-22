using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Contexto de Identity de la prueba de concepto (T026): reemplaza los índices únicos globales de usuario y correo
/// por índices únicos compuestos por institución, más índices parciales para las cuentas sin institución
/// (PostgreSQL trata los nulos como distintos y no se usa <c>NULLS NOT DISTINCT</c>; R-04).
/// </summary>
public class IdentidadDbContext(DbContextOptions<IdentidadDbContext> opciones)
    : IdentityDbContext<Usuario, IdentityRole<Guid>, Guid>(opciones)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        var usuario = builder.Entity<Usuario>();

        // Se retiran los índices globales de Identity sobre el nombre de usuario y el correo normalizados.
        foreach (var indice in usuario.Metadata.GetIndexes()
                     .Where(i => i.Properties.Count == 1 &&
                                 i.Properties[0].Name is nameof(Usuario.NormalizedUserName) or nameof(Usuario.NormalizedEmail))
                     .ToList())
        {
            usuario.Metadata.RemoveIndex(indice);
        }

        usuario.HasIndex(u => new { u.InstitucionId, u.NormalizedUserName })
            .IsUnique().HasFilter("\"InstitucionId\" IS NOT NULL").HasDatabaseName("ux_usuarios_institucion_dni");
        usuario.HasIndex(u => u.NormalizedUserName)
            .IsUnique().HasFilter("\"InstitucionId\" IS NULL").HasDatabaseName("ux_usuarios_plataforma_dni");

        usuario.HasIndex(u => new { u.InstitucionId, u.NormalizedEmail })
            .IsUnique().HasFilter("\"InstitucionId\" IS NOT NULL").HasDatabaseName("ux_usuarios_institucion_correo");
        usuario.HasIndex(u => u.NormalizedEmail)
            .IsUnique().HasFilter("\"InstitucionId\" IS NULL").HasDatabaseName("ux_usuarios_plataforma_correo");
    }
}
