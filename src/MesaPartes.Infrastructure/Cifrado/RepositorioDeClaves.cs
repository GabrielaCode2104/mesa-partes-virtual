using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Seguridad;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MesaPartes.Infrastructure.Cifrado;

/// <summary>
/// Repositorio de <c>claves_institucion</c> (T042) con la conexión del rol <c>mpv_cifrado</c>. Cada consulta filtra
/// por la institución pedida y devuelve las claves tal como están guardadas: envueltas, nunca en claro.
/// </summary>
public sealed class RepositorioDeClaves(IDbContextFactory<ClavesDbContext> fabrica) : IRepositorioDeClaves
{
    public ClaveInstitucion? ObtenerActiva(Guid institucionId)
    {
        using var contexto = fabrica.CreateDbContext();
        return contexto.Claves.AsNoTracking()
            .SingleOrDefault(c => c.InstitucionPropietariaId == institucionId && c.EsActiva);
    }

    public ClaveInstitucion? Obtener(Guid institucionId, int version)
    {
        using var contexto = fabrica.CreateDbContext();
        return contexto.Claves.AsNoTracking()
            .SingleOrDefault(c => c.InstitucionPropietariaId == institucionId && c.Version == version);
    }

    public bool Agregar(ClaveInstitucion clave)
    {
        ArgumentNullException.ThrowIfNull(clave);

        using var contexto = fabrica.CreateDbContext();
        contexto.Claves.Add(clave);
        try
        {
            contexto.SaveChanges();
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return false;
        }
    }
}
