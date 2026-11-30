using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Administracion;

/// <summary>Día inhábil tal como lo ve el administrador.</summary>
public sealed record DiaInhabilVista(Guid Id, DateOnly Fecha, string Motivo);

/// <summary>
/// Días inhábiles de la institución del contexto (T124, FR-031). No se crean, editan ni eliminan días con fecha anterior a hoy en
/// America/Lima (<c>fecha_pasada</c>); una fecha no se repite (<c>dia_inhabil_duplicado</c>).
/// </summary>
public interface IDiasInhabiles
{
    /// <summary>Días inhábiles ordenados por fecha, opcionalmente desde una fecha.</summary>
    Task<IReadOnlyList<DiaInhabilVista>> ListarAsync(DateOnly? desde, CancellationToken cancelacion);

    Task<Resultado<DiaInhabilVista>> CrearAsync(Guid actorId, DateOnly fecha, string? motivo, string? direccionIp, CancellationToken cancelacion);

    /// <summary>Errores: <c>no_encontrado</c>, <c>fecha_pasada</c> (el día guardado o la fecha nueva), <c>dia_inhabil_duplicado</c> y <c>validacion</c>.</summary>
    Task<Resultado<DiaInhabilVista>> EditarAsync(
        Guid actorId, Guid diaId, DateOnly fecha, string? motivo, string? direccionIp, CancellationToken cancelacion);

    /// <summary>Errores: <c>no_encontrado</c> y <c>fecha_pasada</c> (el día guardado ya pasó).</summary>
    Task<Resultado> EliminarAsync(Guid actorId, Guid diaId, string? direccionIp, CancellationToken cancelacion);
}
