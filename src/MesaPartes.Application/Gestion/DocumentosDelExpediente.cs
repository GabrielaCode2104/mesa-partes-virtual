using MesaPartes.Application.Expedientes;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;

namespace MesaPartes.Application.Gestion;

/// <summary>
/// Documentos y hoja de ruta del expediente para el personal (enmienda 19, FR-292). Un documento corregido solo se ve si se envió
/// con una subsanación. El vigente de cada requisito es el último presentado para él, del requisito original o de una subsanación
/// enviada, y los anteriores quedan marcados como reemplazados. El movimiento <c>observado</c> lleva los requisitos observados y
/// <c>subsanado</c> los documentos enviados.
/// </summary>
internal static class DocumentosDelExpediente
{
    public static ExpedienteDeGestionVista Aplicar(
        ExpedienteDeGestionVista vista, TramiteCongelado tramite, IReadOnlyList<Observacion> observaciones, IReadOnlyList<Movimiento> hojaDeRuta)
    {
        var enviados = observaciones.SelectMany(o => o.AdjuntosDeSubsanacion).ToHashSet();
        var visibles = vista.Adjuntos
            .Where(a => a.Rol != RolDeAdjunto.Subsanacion || enviados.Contains(a.Id) || EnviadoAntesDeLaEnmienda(a, observaciones))
            .ToList();

        var vigentes = visibles
            .Where(a => a.RequisitoId is not null && a.Rol is RolDeAdjunto.Requisito or RolDeAdjunto.Subsanacion)
            .GroupBy(a => a.RequisitoId)
            .Select(grupo => grupo.MaxBy(a => (a.SubidoEn, a.Id))!.Id)
            .ToHashSet();
        var adjuntos = visibles
            .Select(a => a.RequisitoId is not null && a.Rol is RolDeAdjunto.Requisito or RolDeAdjunto.Subsanacion
                ? a with { Reemplazado = !vigentes.Contains(a.Id) }
                : a)
            .ToList();

        var secuencias = hojaDeRuta.ToDictionary(m => m.Id, m => m.Secuencia);
        var observadas = observaciones
            .Where(o => secuencias.ContainsKey(o.MovimientoId))
            .ToDictionary(o => secuencias[o.MovimientoId]);
        var subsanadas = observaciones
            .Where(o => o.MovimientoSubsanadoId is { } id && secuencias.ContainsKey(id))
            .ToDictionary(o => secuencias[o.MovimientoSubsanadoId!.Value]);

        var movimientos = vista.Movimientos.Select(m => m.Accion switch
        {
            AccionDeMovimiento.Observado when observadas.TryGetValue(m.Secuencia, out var observada) => m with
            {
                RequisitosObservados = [.. ServicioDeMisExpedientes.RequisitosObservados(observada, tramite).Select(r => r.Texto)],
            },
            AccionDeMovimiento.Subsanado when subsanadas.TryGetValue(m.Secuencia, out var subsanada) => m with
            {
                Adjuntos = [.. subsanada.AdjuntosDeSubsanacion.Where(id => visibles.Any(a => a.Id == id))],
            },
            _ => m,
        }).ToList();

        return vista with { Adjuntos = adjuntos, Movimientos = movimientos };
    }

    /// <summary>
    /// Una subsanación anterior a la enmienda 19 no guardó sus documentos: se toman los corregidos que se subieron mientras su
    /// observación estuvo abierta, para no ocultar al personal lo que ya se envió.
    /// </summary>
    private static bool EnviadoAntesDeLaEnmienda(Presentacion.AdjuntoVista adjunto, IReadOnlyList<Observacion> observaciones)
        => observaciones.Any(o => o.SubsanadaEn is { } subsanadaEn && o.AdjuntosDeSubsanacion.Count == 0
            && adjunto.SubidoEn >= o.ObservadaEn && adjunto.SubidoEn <= subsanadaEn);
}
