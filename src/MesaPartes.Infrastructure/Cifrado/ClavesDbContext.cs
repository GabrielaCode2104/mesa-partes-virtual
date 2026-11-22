using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Persistencia.Configuraciones;
using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Infrastructure.Cifrado;

/// <summary>
/// Contexto reducido para <c>claves_institucion</c> (T042). Se conecta con el rol <c>mpv_cifrado</c>, el único con
/// permisos sobre esa tabla (P022, T038): no usa el interceptor de institución ni el rol de la API.
/// </summary>
public sealed class ClavesDbContext(DbContextOptions<ClavesDbContext> opciones) : DbContext(opciones)
{
    public DbSet<ClaveInstitucion> Claves => Set<ClaveInstitucion>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        // La relación con instituciones (clave foránea) exige que la entidad esté en el modelo.
        modelBuilder.ApplyConfiguration(new InstitucionConfiguracion());
        modelBuilder.ApplyConfiguration(new ClaveInstitucionConfiguracion());
    }
}
