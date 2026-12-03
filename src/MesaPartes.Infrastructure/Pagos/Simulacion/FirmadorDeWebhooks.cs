using System.Globalization;
using MesaPartes.Application.Pagos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Pagos;

namespace MesaPartes.Infrastructure.Pagos.Simulacion;

/// <summary>
/// Firmador de webhooks de prueba (R-210): arma la notificación de una orden como la enviaría Mercado Pago, con la firma válida
/// (la misma plantilla de <see cref="FirmaDeWebhook"/>), inválida o con un <c>ts</c> fuera de tolerancia. Solo <c>Development</c>
/// y <c>Testing</c>.
/// </summary>
public sealed class FirmadorDeWebhooks(IReloj reloj)
{
    public const string FirmaValida = "valida";
    public const string FirmaInvalida = "invalida";
    public const string FirmaAntigua = "antigua";

    /// <summary>Notificación de la orden firmada según <paramref name="tipoDeFirma"/> con el reloj del servidor.</summary>
    public NotificacionDePago Firmar(string ordenId, string secreto, string requestId, string? tipoDeFirma = FirmaValida)
    {
        ArgumentException.ThrowIfNullOrEmpty(secreto);
        var ahora = reloj.AhoraUtc;
        var instante = tipoDeFirma == FirmaAntigua ? ahora - FirmaDeWebhook.Tolerancia - TimeSpan.FromMinutes(1) : ahora;
        var ts = instante.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var firma = tipoDeFirma == FirmaInvalida
            ? new string('0', 64)
            : FirmaDeWebhook.Calcular(secreto, FirmaDeWebhook.Manifiesto(ordenId, requestId, ts));
        return new NotificacionDePago(ordenId, "order", FirmaDeWebhook.Encabezado(ts, firma), requestId);
    }
}
