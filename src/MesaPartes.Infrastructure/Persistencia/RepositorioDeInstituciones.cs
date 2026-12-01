using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>
/// Adaptador de <see cref="IRepositorioDeInstituciones"/> sobre el <see cref="MesaPartesDbContext"/> de la solicitud (T082). Las
/// instituciones son datos de plataforma: sin filtro global, con las políticas RLS de T080. El orden de las listas se resuelve en la
/// base de datos con columnas no cifradas (nombre y subdominio); la búsqueda por texto toma los comodines como texto.
/// </summary>
public sealed class RepositorioDeInstituciones(MesaPartesDbContext db) : IRepositorioDeInstituciones
{
    private const string UnicidadDelSubdominio = "ux_instituciones_subdominio";

    public Task<Institucion?> ObtenerAsync(Guid id, CancellationToken cancelacion)
        => db.Set<Institucion>().FirstOrDefaultAsync(i => i.Id == id, cancelacion);

    public Task<bool> ExisteSubdominioAsync(string subdominio, CancellationToken cancelacion)
        => db.Set<Institucion>().AsNoTracking().AnyAsync(i => i.Subdominio == subdominio, cancelacion);

    public void Agregar(Institucion institucion) => db.Add(institucion);

    public async Task<bool> GuardarAsync(CancellationToken cancelacion)
    {
        try
        {
            await db.SaveChangesAsync(cancelacion);
            return true;
        }
        catch (DbUpdateException excepcion) when (
            excepcion.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: UnicidadDelSubdominio })
        {
            // Dos registros a la vez con el mismo subdominio: gana uno. Se descarta lo pendiente (incluida la auditoría del perdedor).
            db.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task<IReadOnlyList<Institucion>> ListarAsync(string? termino, int pagina, int tamano, CancellationToken cancelacion)
    {
        IQueryable<Institucion> consulta = db.Set<Institucion>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(termino))
        {
            var patron = $"%{EscaparComodines(termino)}%";
            consulta = consulta.Where(i => EF.Functions.ILike(i.Nombre, patron, "\\") || EF.Functions.ILike(i.Subdominio, patron, "\\"));
        }

        return await consulta
            .OrderBy(i => i.Nombre).ThenBy(i => i.Subdominio)
            .Skip((pagina - 1) * tamano).Take(tamano)
            .ToListAsync(cancelacion);
    }

    public Task<int> ContarSuperadministradoresActivosAsync(CancellationToken cancelacion)
        => db.Set<Usuario>().AsNoTracking().CountAsync(u => u.EsSuperadministrador && u.Estado == Usuario.EstadoActivo, cancelacion);

    public async Task<IReadOnlySet<Guid>> IdsConAdministradorAsync(CancellationToken cancelacion)
        => (await db.Database.SqlQuery<Guid>($"SELECT f AS \"Value\" FROM instituciones_con_administrador() AS f").ToListAsync(cancelacion))
            .ToHashSet();

    private static string EscaparComodines(string texto)
        => texto.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
}
