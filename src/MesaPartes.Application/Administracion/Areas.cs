using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Administracion;

/// <summary>
/// Un área de la institución tal como la entrega la API (esquema <c>Area</c> del contrato). <c>PersonasQueAtienden</c> cuenta los
/// perfiles activos de responsable de área o de director con esa área (enmienda 19 del módulo 2, FR-293).
/// </summary>
public sealed record AreaVista(Guid Id, string Nombre, string? Descripcion, bool Activa, int PersonasQueAtienden = 0);

/// <summary>
/// Áreas de la institución del contexto (T123, FR-027). Todo es de la institución de la sesión: un área de otra institución es
/// <c>no_encontrado</c>. El nombre es único sin distinguir mayúsculas (<c>area_duplicada</c>) y el área se desactiva, no se borra.
/// Cada cambio queda en la auditoría.
/// </summary>
public interface IAreas
{
    /// <summary>Todas las áreas (activas y desactivadas) ordenadas por nombre.</summary>
    Task<IReadOnlyList<AreaVista>> ListarAsync(CancellationToken cancelacion);

    /// <summary>Crea un área. Errores: <c>validacion</c> y <c>area_duplicada</c>.</summary>
    Task<Resultado<AreaVista>> CrearAsync(Guid actorId, string? nombre, string? descripcion, string? direccionIp, CancellationToken cancelacion);

    /// <summary>Edita nombre y descripción. Errores: <c>no_encontrado</c>, <c>validacion</c> y <c>area_duplicada</c>.</summary>
    Task<Resultado<AreaVista>> EditarAsync(
        Guid actorId, Guid areaId, string? nombre, string? descripcion, string? direccionIp, CancellationToken cancelacion);

    /// <summary>Desactiva el área (conserva el historial). Error: <c>no_encontrado</c>.</summary>
    Task<Resultado> DesactivarAsync(Guid actorId, Guid areaId, string? direccionIp, CancellationToken cancelacion);
}
