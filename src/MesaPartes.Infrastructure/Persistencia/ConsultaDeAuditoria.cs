using MesaPartes.Application.Auditoria;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Identidad;
using MesaPartes.Infrastructure.Identidad;
using MesaPartes.Infrastructure.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>Lista de auditoría de la institución del contexto (T124, FR-036); el aislamiento lo da el filtro global y la RLS.</summary>
public sealed class ConsultaDeAuditoria(MesaPartesDbContext db) : IConsultaDeAuditoria
{
    public async Task<Resultado<PaginaDeAuditoria>> ListarAsync(
        string? accion, DateTimeOffset? desde, DateTimeOffset? hasta, int pagina, Guid usuarioActualId, CancellationToken cancelacion)
    {
        if (pagina < 1)
        {
            return Resultado.Fallo<PaginaDeAuditoria>(ErrorDeDominio.Validacion("validacion", "La página debe ser 1 o mayor."));
        }

        var consulta = db.Set<EventoDeAuditoria>().AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(accion))
        {
            var buscada = accion.Trim();
            consulta = consulta.Where(e => e.Accion == buscada);
        }

        if (desde is { } desdeInstante)
        {
            consulta = consulta.Where(e => e.OcurrioEn >= desdeInstante);
        }

        if (hasta is { } hastaInstante)
        {
            consulta = consulta.Where(e => e.OcurrioEn <= hastaInstante);
        }

        var total = await consulta.CountAsync(cancelacion);
        var eventos = await consulta
            .OrderByDescending(e => e.OcurrioEn).ThenByDescending(e => e.Id)
            .Skip((pagina - 1) * IConsultaDeAuditoria.TamanoDePagina)
            .Take(IConsultaDeAuditoria.TamanoDePagina)
            .Select(e => new { e.Id, e.OcurrioEn, e.Accion, e.ActorRol, e.EntidadTipo, e.EntidadId, e.Resultado, e.Motivo })
            .ToListAsync(cancelacion);

        var nombres = await NombresDeLasEntidadesAsync(
            [.. eventos.Where(e => e.EntidadId is not null).Select(e => (e.EntidadTipo, e.EntidadId!.Value))], cancelacion);

        var totalDePaginas = Math.Max(1, (int)Math.Ceiling(total / (double)IConsultaDeAuditoria.TamanoDePagina));
        return Resultado.Exito(new PaginaDeAuditoria(
            pagina,
            totalDePaginas,
            [.. eventos.Select(e => new EventoDeAuditoriaVista(
                e.Id, e.OcurrioEn, e.Accion, e.ActorRol, e.EntidadTipo, e.EntidadId,
                e.Resultado == ResultadoDeAuditoria.Exito ? "correcto" : "rechazado", e.Motivo,
                e.EntidadId is { } id ? nombres.GetValueOrDefault((e.EntidadTipo ?? string.Empty, id)) : null,
                e.EntidadTipo == TipoUsuario && e.EntidadId == usuarioActualId))]));
    }

    private const string TipoUsuario = "usuario";
    private const string TipoArea = "area";

    /// <summary>
    /// Nombre de las personas y las áreas a las que se refieren los eventos (T177, P081). Solo se resuelven las personas con perfil
    /// de personal en la institución y las áreas de la institución: ambas consultas pasan por el filtro global de la institución
    /// activa, así que una entidad de otra institución o un administrado quedan sin nombre. Nunca se leen DNI, correos ni celulares.
    /// </summary>
    private async Task<Dictionary<(string Tipo, Guid Id), string>> NombresDeLasEntidadesAsync(
        IReadOnlyList<(string? Tipo, Guid Id)> entidades, CancellationToken cancelacion)
    {
        var nombres = new Dictionary<(string Tipo, Guid Id), string>();

        var usuarios = entidades.Where(e => e.Tipo == TipoUsuario).Select(e => e.Id).Distinct().ToList();
        if (usuarios.Count > 0)
        {
            var delPersonal = await db.Set<PerfilPersonal>().AsNoTracking()
                .Where(p => usuarios.Contains(p.UsuarioId)).Select(p => p.UsuarioId).Distinct().ToListAsync(cancelacion);
            // Se leen las entidades completas porque el interceptor descifra los nombres al materializarlas.
            foreach (var cuenta in await db.Set<Usuario>().AsNoTracking().Where(u => delPersonal.Contains(u.Id)).ToListAsync(cancelacion))
            {
                if (!string.IsNullOrWhiteSpace(cuenta.Nombres))
                {
                    nombres[(TipoUsuario, cuenta.Id)] = cuenta.Nombres;
                }
            }
        }

        var areas = entidades.Where(e => e.Tipo == TipoArea).Select(e => e.Id).Distinct().ToList();
        if (areas.Count > 0)
        {
            foreach (var area in await db.Set<Area>().AsNoTracking().Where(a => areas.Contains(a.Id)).Select(a => new { a.Id, a.Nombre }).ToListAsync(cancelacion))
            {
                nombres[(TipoArea, area.Id)] = area.Nombre;
            }
        }

        return nombres;
    }
}
