using MesaPartes.Domain.Expedientes;

namespace MesaPartes.Application.Gestion;

/// <summary>
/// Lectura de la hoja de ruta y de la ruta sugerida para el personal (enmienda 32, FR-314). No modifica ningún movimiento: la
/// hoja de ruta es de solo inserción (FR-230).
/// </summary>
public static class HojaDeRutaDeGestion
{
    /// <summary>
    /// El área de origen que se muestra en cada movimiento, en el orden de <paramref name="movimientos"/>. Un movimiento antiguo
    /// cuyo origen es igual a su destino toma el destino del movimiento anterior que tenga áreas o, si no hay ninguno, el área
    /// del primer paso de la ruta (<paramref name="areaInicial"/>). Un movimiento sin áreas queda sin origen.
    /// </summary>
    public static IReadOnlyList<Guid?> OrigenesReales(IReadOnlyList<Movimiento> movimientos, Guid? areaInicial)
    {
        ArgumentNullException.ThrowIfNull(movimientos);
        var origenes = new List<Guid?>(movimientos.Count);
        var destinoAnterior = areaInicial;
        foreach (var movimiento in movimientos)
        {
            var origen = movimiento.AreaOrigenId;
            if (origen is { } area && movimiento.AreaDestinoId == area && destinoAnterior is { } anterior && anterior != area)
            {
                origen = anterior;
            }

            origenes.Add(origen);
            destinoAnterior = movimiento.AreaDestinoId ?? destinoAnterior;
        }

        return origenes;
    }

    /// <summary>
    /// Estado de un paso de la ruta: <c>hecho</c> (se muestra «Completado»), <c>actual</c> («En curso») o <c>pendiente</c>. Resuelto,
    /// notificado o archivado, hasta el paso en que se resolvió está completado y ninguno queda en curso.
    /// </summary>
    public static string EstadoDelPaso(int orden, int pasoRutaActual, string estadoDelExpediente)
    {
        var terminado = estadoDelExpediente is EstadoDeExpediente.Resuelto or EstadoDeExpediente.Notificado or EstadoDeExpediente.Archivado;
        if (terminado)
        {
            return orden <= pasoRutaActual ? "hecho" : "pendiente";
        }

        return orden < pasoRutaActual ? "hecho" : orden == pasoRutaActual ? "actual" : "pendiente";
    }
}
