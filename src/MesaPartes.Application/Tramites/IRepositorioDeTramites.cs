using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tramites;

/// <summary>Área de la institución tal como la necesita un trámite.</summary>
public sealed record AreaDeTramite(Guid Id, string Nombre, bool Activa);

/// <summary>
/// Puerto de persistencia de los trámites, que implementa Infrastructure (T228). Toda operación es de la institución activa:
/// el filtro global y RLS lo garantizan (principio II). <c>Agregar</c> y los cambios en entidades rastreadas se guardan con
/// <see cref="GuardarCambiosAsync"/>, junto con los eventos de auditoría de la misma unidad de trabajo.
/// </summary>
public interface IRepositorioDeTramites
{
    /// <summary>Trámite con sus requisitos y su ruta, o nulo si no existe en la institución.</summary>
    Task<Tramite?> ObtenerAsync(Guid id, CancellationToken cancelacion);

    /// <summary>Trámites de la institución ordenados por nombre; con <paramref name="soloActivos"/> solo los activos.</summary>
    Task<IReadOnlyList<Tramite>> ListarAsync(bool soloActivos, CancellationToken cancelacion);

    /// <summary>Si ya hay un trámite con ese nombre (sin distinguir mayúsculas), salvo <paramref name="exceptoId"/>.</summary>
    Task<bool> NombreEnUsoAsync(string nombre, Guid? exceptoId, CancellationToken cancelacion);

    /// <summary>Áreas de la institución, activas y desactivadas.</summary>
    Task<IReadOnlyList<AreaDeTramite>> AreasAsync(CancellationToken cancelacion);

    /// <summary>El área con ese nombre (sin distinguir mayúsculas); la crea activa si no existe (semilla, FR-206).</summary>
    Task<Guid> ObtenerOCrearAreaAsync(string nombre, CancellationToken cancelacion);

    void Agregar(Tramite tramite);

    /// <summary>
    /// Abre la transacción de la unidad de trabajo y toma el bloqueo consultivo del horario de la institución (FR-264, R-215):
    /// el que vacía el horario toma el mismo, así que quien activa un trámite espera a que termine y después lee el horario ya
    /// confirmado. Se confirma con <see cref="GuardarCambiosAsync"/>; si no se guarda, se revierte al terminar la solicitud.
    /// </summary>
    Task BloquearHorarioAsync(CancellationToken cancelacion);

    /// <summary>Si la institución tiene al menos un tramo de horario, leído de la base (sin caché), para usarlo bajo el bloqueo.</summary>
    Task<bool> InstitucionTieneHorarioAsync(CancellationToken cancelacion);

    /// <summary>Tipo de la institución activa: <c>publica</c> o <c>privada</c> (FR-274).</summary>
    Task<string> TipoDeInstitucionAsync(CancellationToken cancelacion);

    /// <summary>Configuración guardada o <see cref="ConfiguracionDeTramites.PorDefecto"/> si la institución no tiene fila.</summary>
    Task<ConfiguracionDeTramites> ObtenerConfiguracionAsync(CancellationToken cancelacion);

    void GuardarConfiguracion(ConfiguracionDeTramites configuracion);

    Task GuardarCambiosAsync(CancellationToken cancelacion);
}
