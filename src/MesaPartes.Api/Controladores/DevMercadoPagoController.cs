using MesaPartes.Api.Contratos;
using MesaPartes.Application.Pagos;
using MesaPartes.Domain.Compartido;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Simulador de Mercado Pago (T273, FR-224, FR-262, R-210): página de pago simulada y envío de webhooks firmados al procesador
/// real. Responde <c>404</c> fuera de <c>Development</c> y <c>Testing</c> y también si el simulador no está registrado, que es lo
/// que ocurre en cualquier otro entorno (Infrastructure no lo registra y la API no arranca con <c>MercadoPago:Modo = Simulado</c>).
/// </summary>
[ApiController]
[Route("dev/mercadopago")]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class DevMercadoPagoController(IHostEnvironment entorno, ISimuladorDeMercadoPago? simulador = null) : ControllerBase
{
    private static readonly string[] Resultados = ["aprobado", "rechazado", "pendiente", "reembolsado"];
    private static readonly string[] Firmas = ["valida", "invalida", "antigua"];

    private ISimuladorDeMercadoPago? Disponible
        => entorno.IsDevelopment() || entorno.IsEnvironment("Testing") ? simulador : null;

    /// <summary><c>paginaDePagoSimulada</c>.</summary>
    [HttpGet("checkout/{ordenId}")]
    public IActionResult PaginaDePago(string ordenId)
        => Disponible?.PaginaDePago(ordenId) is { } pagina ? Content(pagina, "text/html; charset=utf-8") : NotFound();

    /// <summary>
    /// Botones de la página simulada: fija el resultado, entrega el webhook firmado y vuelve a la dirección de retorno, como lo
    /// haría Mercado Pago. Es un <c>GET</c> porque la página no puede enviar el encabezado CSRF; solo existe en desarrollo y pruebas.
    /// </summary>
    [HttpGet("checkout/{ordenId}/resultado/{resultado}")]
    public async Task<IActionResult> ElegirResultadoAsync(string ordenId, string resultado, CancellationToken cancelacion)
    {
        if (Disponible is not { } simulador || simulador.RetornoDe(ordenId) is not { } retorno || resultado is not ("aprobado" or "rechazado" or "pendiente"))
        {
            return NotFound();
        }

        await simulador.SimularAsync(new SimulacionDeWebhook(ordenId, resultado, null, 1), cancelacion);
        return Redirect(retorno);
    }

    /// <summary><c>simularWebhook</c>: devuelve el código del endpoint real en cada repetición.</summary>
    [HttpPost("simular")]
    public async Task<IActionResult> SimularAsync([FromBody] SimulacionDeWebhook simulacion, CancellationToken cancelacion)
    {
        if (Disponible is not { } simulador)
        {
            return NotFound();
        }

        if (!Resultados.Contains(simulacion.Resultado, StringComparer.Ordinal)
            || (simulacion.Firma is { } firma && !Firmas.Contains(firma, StringComparer.Ordinal))
            || simulacion.Repeticiones is < 1 or > 20)
        {
            return RespuestasDeError.De(ErrorDeDominio.Validacion("validacion", "Revise el resultado, la firma y las repeticiones."));
        }

        var codigos = await simulador.SimularAsync(simulacion, cancelacion);
        return codigos.Count == 0 ? NotFound() : Ok(new { respuestas = codigos });
    }
}
