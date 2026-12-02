using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Domain.Expedientes;

/// <summary>Requisito tal como estaba al presentarse el expediente.</summary>
public sealed record RequisitoCongelado(
    Guid Id, int Orden, string Texto, bool Obligatorio, string Modalidad, string? NombreDocumento, string Condicion);

/// <summary>Paso de la ruta sugerida tal como estaba al presentarse el expediente.</summary>
public sealed record PasoCongelado(int Orden, Guid AreaId, string Accion);

/// <summary>
/// Copia congelada del trámite con que se presentó un expediente (FR-253; data-model.md <c>expedientes.tramite_congelado</c>):
/// nombre, descripción, costo, plazo, área, requisitos con su condición y ruta, en el orden que definió la institución. Los
/// cambios posteriores del trámite no la afectan. No contiene datos personales.
/// </summary>
public sealed record TramiteCongelado(
    Guid TramiteId, string Nombre, string Descripcion, Dinero Costo, int PlazoDiasHabiles, Guid AreaId,
    IReadOnlyList<RequisitoCongelado> Requisitos, IReadOnlyList<PasoCongelado> Ruta)
{
    /// <summary>Copia los datos vigentes del trámite; los requisitos y los pasos se ordenan por su <c>Orden</c> (enmienda 7).</summary>
    public static TramiteCongelado Desde(Tramite tramite)
    {
        ArgumentNullException.ThrowIfNull(tramite);
        return new TramiteCongelado(
            tramite.Id, tramite.Nombre, tramite.Descripcion, tramite.Costo, tramite.PlazoDiasHabiles, tramite.AreaId,
            [.. tramite.Requisitos.OrderBy(r => r.Orden)
                .Select(r => new RequisitoCongelado(r.Id, r.Orden, r.Texto, r.Obligatorio, r.Modalidad, r.NombreDocumento, r.Condicion))],
            [.. tramite.Ruta.OrderBy(p => p.Orden).Select(p => new PasoCongelado(p.Orden, p.AreaId, p.Accion))]);
    }

    /// <summary>
    /// Requisitos que corresponden según la relación declarada (FR-270, FR-272): los de condición «solo si el representante no
    /// es padre ni madre» (la carta poder simple) se piden solo al apoderado. Conservan el orden de la institución.
    /// </summary>
    public IReadOnlyList<RequisitoCongelado> RequisitosExigibles(string relacion)
        => [.. Requisitos.Where(r => r.Condicion != CondicionDeRequisito.RepresentanteNoPadreMadre || relacion == RelacionConElBeneficiario.Apoderado)];
}
