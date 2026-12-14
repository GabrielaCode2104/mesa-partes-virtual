using MesaPartes.Application.Tramites;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Pagos;

namespace MesaPartes.Application.Pagos;

/// <summary>
/// «Actualizar estado» del pago (T508, enmienda 32, FR-321, FR-219, FR-220, principio IV). Si el último intento sigue pendiente con su
/// orden, la consulta a Mercado Pago de servidor a servidor con la credencial de la institución y aplica lo que informa por el mismo
/// procesamiento idempotente del webhook, de modo que una aprobación repetida no duplica el pago, la constancia ni el aviso. Lo que
/// trae el navegador no se usa para nada. Si Mercado Pago no responde, no cambia nada y se devuelve <c>pago_no_disponible</c> (503).
/// El límite de una consulta cada 5 segundos lo aplica la API (429) antes de llegar aquí.
/// </summary>
public sealed class ReconsultaDePago(
    IRepositorioDePagos repositorio,
    IProcesadorDeNotificacionesDePago procesador,
    IPagos pagos) : IReconsultaDePago
{
    public async Task<Resultado<EstadoDelPagoVista>> ReconsultarAsync(Guid solicitanteId, Guid expedienteId, CancellationToken cancelacion)
    {
        var expediente = await repositorio.ExpedienteDelSolicitanteAsync(expedienteId, solicitanteId, cancelacion);
        if (expediente is null)
        {
            return Resultado.Fallo<EstadoDelPagoVista>(ErrorDeDominio.NoEncontrado("no_encontrado", "El expediente no existe."));
        }

        // Solo un intento pendiente con orden tiene algo que consultar; en los demás casos se devuelve el estado guardado.
        var intentos = await repositorio.IntentosAsync(expediente.Id, cancelacion);
        var ultimo = intentos.Count == 0 ? null : intentos[0];
        if (ultimo is { Estado: EstadoDePago.Pendiente, OrdenId: { Length: > 0 } ordenId })
        {
            var resultado = await procesador.ReconsultarAsync(ordenId, cancelacion);
            if (resultado == ResultadoDeNotificacion.ProveedorNoDisponible)
            {
                return Resultado.Fallo<EstadoDelPagoVista>(ErroresDelModuloDos.Obtener("pago_no_disponible"));
            }
        }

        return await pagos.ObtenerEstadoAsync(solicitanteId, expedienteId, cancelacion);
    }
}
