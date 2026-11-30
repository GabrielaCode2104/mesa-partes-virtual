using MesaPartes.Application.Auditoria;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>Lista de auditoría de la institución del contexto (T124, FR-036); el aislamiento lo da el filtro global y la RLS.</summary>
public sealed class ConsultaDeAuditoria(MesaPartesDbContext db) : IConsultaDeAuditoria
{
    public async Task<Resultado<PaginaDeAuditoria>> ListarAsync(
        string? accion, DateTimeOffset? desde, DateTimeOffset? hasta, int pagina, CancellationToken cancelacion)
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

        var totalDePaginas = Math.Max(1, (int)Math.Ceiling(total / (double)IConsultaDeAuditoria.TamanoDePagina));
        return Resultado.Exito(new PaginaDeAuditoria(
            pagina,
            totalDePaginas,
            [.. eventos.Select(e => new EventoDeAuditoriaVista(
                e.Id, e.OcurrioEn, e.Accion, e.ActorRol, e.EntidadTipo, e.EntidadId,
                e.Resultado == ResultadoDeAuditoria.Exito ? "correcto" : "rechazado", e.Motivo))]));
    }
}
