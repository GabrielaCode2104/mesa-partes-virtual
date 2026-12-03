using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Api.Middleware;
using MesaPartes.Application.Pagos;
using MesaPartes.Application.Puertos;
using MesaPartes.Application.Tramites;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Webhook de Mercado Pago (T273, FR-219, FR-221, FR-254): público, sin sesión y exento de CSRF porque lo llama el proveedor; se
/// autentica por <c>x-signature</c>. La institución sale del <c>Host</c>. El cuerpo nunca se lee (solo importa <c>data.id</c>,
/// que luego se consulta a Mercado Pago) y tiene límite de tamaño y de solicitudes. Responde <c>200</c> (aplicado, duplicado o
/// ignorado sin revelar nada), <c>401</c> (firma inválida) o <c>503</c> (Mercado Pago no respondió; el proveedor reintenta).
/// </summary>
[ApiController]
[Route("pagos/notificaciones/mercadopago")]
[AllowAnonymous]
public sealed class WebhookMercadoPagoController(IProcesadorDeNotificacionesDePago procesador, IContextoDeInstitucion contexto) : ControllerBase
{
    private const long LimiteDelCuerpo = 64 * 1024;

    [HttpPost]
    [ExentoDeCsrf]
    [DisponibleConInstitucionDesactivada]
    [RequestSizeLimit(LimiteDelCuerpo)]
    [EnableRateLimiting(PoliticasDeLimite.NotificacionesDePago)]
    public async Task<IActionResult> RecibirAsync(CancellationToken cancelacion)
    {
        // Sin institución (dominio de la plataforma o subdominio desconocido) no hay firma secreta con que validar.
        if (!contexto.EstaFijado || contexto.EsPlataforma)
        {
            return RespuestasDeError.De(ErroresDelModuloDos.Obtener("firma_invalida"));
        }

        var notificacion = new NotificacionDePago(
            Request.Query["data.id"].FirstOrDefault(),
            Request.Query["type"].FirstOrDefault(),
            Request.Headers["x-signature"].FirstOrDefault(),
            Request.Headers["x-request-id"].FirstOrDefault());
        var resultado = await procesador.ProcesarAsync(notificacion, cancelacion);
        return resultado switch
        {
            ResultadoDeNotificacion.FirmaInvalida => RespuestasDeError.De(ErroresDelModuloDos.Obtener("firma_invalida")),
            _ => StatusCode(RespuestaDeNotificacion.CodigoHttp(resultado)),
        };
    }
}
