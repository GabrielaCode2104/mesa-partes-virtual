using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Tramites;

/// <summary>
/// Fila de <c>configuracion_tramites</c> (PA-01, FR-256): una por institución, con el plazo de subsanación y el umbral de «por
/// vencer». Si la institución no tiene fila valen los valores por defecto (2 y 0).
/// </summary>
public class ConfiguracionDeTramitesInstitucion : IPerteneceAInstitucion
{
    /// <summary>También es la clave: una fila por institución.</summary>
    public Guid InstitucionId { get; set; }

    public int PlazoSubsanacionDias { get; set; }

    public int UmbralPorVencerDias { get; set; }
}
