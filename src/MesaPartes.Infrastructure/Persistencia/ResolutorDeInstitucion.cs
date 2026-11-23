using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Instituciones;
using Npgsql;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>
/// Adaptador de <see cref="IResolutorDeInstitucion"/> (T066, R-02, FR-004, FR-005): llama a la función
/// <c>SECURITY DEFINER</c> <c>resolver_subdominio</c> con el rol de la API, antes de que exista contexto de institución. La
/// función devuelve solo identificador y estado. Se guarda en caché 60 s por subdominio (R-10); un subdominio inexistente no
/// se cachea para que no se llene la caché con nombres inventados.
/// </summary>
public sealed class ResolutorDeInstitucion(NpgsqlDataSource origen, ICacheDeInstitucion cache) : IResolutorDeInstitucion
{
    public async Task<InstitucionResuelta?> ResolverAsync(string subdominio, CancellationToken cancelacion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subdominio);
        try
        {
            // Clave de plataforma: la resolución ocurre antes de saber a qué institución pertenece la solicitud.
            return await cache.ObtenerOCrearAsync(
                null,
                ClavesDeCache.Subdominio(subdominio),
                async ct => await ConsultarAsync(subdominio, ct) ?? throw new SubdominioInexistenteException(),
                ClavesDeCache.VigenciaDeSubdominio,
                cancelacion: cancelacion);
        }
        catch (SubdominioInexistenteException)
        {
            return null;
        }
    }

    private async Task<InstitucionResuelta?> ConsultarAsync(string subdominio, CancellationToken cancelacion)
    {
        await using var comando = origen.CreateCommand("SELECT institucion_id, estado FROM resolver_subdominio($1)");
        comando.Parameters.AddWithValue(subdominio);
        await using var lector = await comando.ExecuteReaderAsync(cancelacion);
        if (!await lector.ReadAsync(cancelacion))
        {
            return null;
        }

        return new InstitucionResuelta(lector.GetGuid(0), lector.GetString(1) == Institucion.EstadoActiva);
    }

    private sealed class SubdominioInexistenteException : Exception;
}
