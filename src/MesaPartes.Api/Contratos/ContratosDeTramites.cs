using MesaPartes.Application.Tramites;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Api.Contratos;

/// <summary>Advertencia que no bloquea el guardado (esquema <c>TramiteGuardado.advertencias</c>); el índice del requisito empieza en 1.</summary>
public sealed record AdvertenciaRespuesta(string Codigo, string Mensaje, int RequisitoIndice)
{
    private const string MensajeDelDni =
        "Este requisito menciona el DNI. Según el Decreto Legislativo 1246 no se debe exigir copia del DNI. Revise si de verdad la necesita.";

    public static AdvertenciaRespuesta De(AdvertenciaDeRequisito advertencia)
    {
        ArgumentNullException.ThrowIfNull(advertencia);
        return new AdvertenciaRespuesta(advertencia.Codigo, MensajeDelDni, advertencia.Posicion);
    }
}

/// <summary>Respuesta de crear o editar un trámite (esquema <c>TramiteGuardado</c>).</summary>
public sealed record TramiteGuardadoRespuesta(TramiteAdminVista Tramite, IReadOnlyList<AdvertenciaRespuesta> Advertencias)
{
    public static TramiteGuardadoRespuesta De(TramiteGuardado guardado)
    {
        ArgumentNullException.ThrowIfNull(guardado);
        return new TramiteGuardadoRespuesta(guardado.Tramite, [.. guardado.Advertencias.Select(AdvertenciaRespuesta.De)]);
    }
}
