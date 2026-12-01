using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Auditoria;

/// <summary>
/// Evento de auditoría tal como lo ve el administrador de la institución: sin dirección IP, huella ni datos personales (FR-035).
/// <paramref name="EntidadNombre"/> es el nombre de la persona del personal o del área a la que se refiere el evento (T177, P081);
/// es nulo si no se puede resolver. <paramref name="EntidadEsUsted"/> indica que la entidad es la cuenta que consulta.
/// </summary>
public sealed record EventoDeAuditoriaVista(
    Guid Id, DateTimeOffset OcurrioEn, string Accion, string? ActorRol, string? EntidadTipo, Guid? EntidadId, string Resultado, string? Motivo,
    string? EntidadNombre = null, bool EntidadEsUsted = false);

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
    /// <remarks><paramref name="usuarioActualId"/> es la cuenta que consulta: sirve para marcar los eventos sobre ella como «Usted».</remarks>
    Task<Resultado<PaginaDeAuditoria>> ListarAsync(
        string? accion, DateTimeOffset? desde, DateTimeOffset? hasta, int pagina, Guid usuarioActualId, CancellationToken cancelacion);
}
