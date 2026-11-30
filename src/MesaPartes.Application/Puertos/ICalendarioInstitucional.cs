using MesaPartes.Application.Administracion;

namespace MesaPartes.Application.Puertos;

/// <summary>
/// Puerto con el que los demás módulos obtienen el horario de atención y los días inhábiles de la institución del contexto para
/// el cálculo de plazos y de horarios de notificación (T124, FR-032). La respuesta se guarda en caché y se invalida al cambiar el
/// horario o los días inhábiles.
/// </summary>
public interface ICalendarioInstitucional
{
    Task<CalendarioDeLaInstitucion> ObtenerAsync(CancellationToken cancelacion);
}
