using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Auditoria;

/// <summary>Evento de auditoría tal como lo ve el administrador de la institución: sin dirección IP, huella ni datos personales (FR-035).</summary>
public sealed record EventoDeAuditoriaVista(
    Guid Id, DateTimeOffset OcurrioEn, string Accion, string? ActorRol, string? EntidadTipo, Guid? EntidadId, string Resultado, string? Motivo);

/// <summary>Una página de la lista de auditoría.</summary>
public sealed record PaginaDeAuditoria(int Pagina, int TotalPaginas, IReadOnlyList<EventoDeAuditoriaVista> Eventos);

/// <summary>
/// Consulta de la auditoría de la institución del contexto (T124, FR-036): del evento más reciente al más antiguo, con filtros
/// opcionales por acción y fechas y páginas de <see cref="TamanoDePagina"/> eventos.
/// </summary>
public interface IConsultaDeAuditoria
{
    /// <summary>Eventos por página.</summary>
    const int TamanoDePagina = 20;

    /// <summary>Error: <c>validacion</c> si la página es menor que 1. Una página posterior a la última devuelve la lista vacía.</summary>
    Task<Resultado<PaginaDeAuditoria>> ListarAsync(
        string? accion, DateTimeOffset? desde, DateTimeOffset? hasta, int pagina, CancellationToken cancelacion);
}
