namespace MesaPartes.Application.Puertos;

/// <summary>Un trámite activo, tal como se lista en el rechazo de un horario sin tramos (FR-264).</summary>
public sealed record TramiteActivoResumen(Guid Id, string Nombre);

/// <summary>Trámites activos de la institución: el total y los primeros por nombre (hasta el máximo pedido).</summary>
public sealed record TramitesActivos(int Total, IReadOnlyList<TramiteActivoResumen> Primeros)
{
    public static TramitesActivos Ninguno { get; } = new(0, []);
}

/// <summary>
/// Puerto con el que el horario de atención (módulo 1) sabe si la institución del contexto tiene trámites activos (FR-264, R-215).
/// Es la única conexión entre los módulos: el módulo 1 solo conoce este puerto y el módulo 2 lo implementa. Mientras no haya
/// implementación del módulo 2 vale <see cref="SinTramitesActivos"/>.
/// </summary>
public interface IConsultaDeTramitesActivos
{
    /// <summary>Total de trámites activos y los primeros <paramref name="maximo"/> ordenados por nombre.</summary>
    Task<TramitesActivos> ConsultarAsync(int maximo, CancellationToken cancelacion);
}

/// <summary>Implementación por defecto: ninguna institución tiene trámites activos (el módulo 2 no está instalado).</summary>
public sealed class SinTramitesActivos : IConsultaDeTramitesActivos
{
    public Task<TramitesActivos> ConsultarAsync(int maximo, CancellationToken cancelacion) => Task.FromResult(TramitesActivos.Ninguno);
}
