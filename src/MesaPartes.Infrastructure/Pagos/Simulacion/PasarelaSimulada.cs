using System.Collections.Concurrent;
using MesaPartes.Application.Pagos;

namespace MesaPartes.Infrastructure.Pagos.Simulacion;

/// <summary>
/// Pasarela de pagos en memoria para <c>Development</c> y <c>Testing</c> (R-210): crea órdenes con la página de pago simulada y
/// devuelve en la consulta el estado que fijó el simulador. Acepta cualquier token como cuenta de Perú. Nunca se registra fuera de
/// esos entornos (regla de arquitectura 8).
/// </summary>
public sealed class PasarelaSimulada : IPasarelaDePagos
{
    /// <summary>Ruta pública (detrás del Worker) de la página de pago simulada.</summary>
    public const string RutaDeLaPagina = "/api/dev/mercadopago/checkout/";

    private readonly ConcurrentDictionary<string, OrdenSimulada> _ordenes = new(StringComparer.Ordinal);

    public bool EsSimulada => true;

    /// <summary>Simula que la API de Mercado Pago no responde (503 en el webhook, <c>pasarela_no_disponible</c> al iniciar).</summary>
    public bool Caida { get; set; }

    public Task<OrdenCreada> CrearOrdenAsync(string accessToken, SolicitudDeOrden solicitud, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        FallarSiEstaCaida();
        var ordenId = "SIM" + solicitud.ClaveDeIdempotencia.ToString("N").ToUpperInvariant();
        var orden = _ordenes.GetOrAdd(ordenId, _ => new OrdenSimulada(solicitud.Referencia, solicitud.Monto.Monto, solicitud.Concepto, solicitud.UrlDeRetorno));
        var origen = Uri.TryCreate(solicitud.UrlDeRetorno, UriKind.Absolute, out var retorno) ? retorno.GetLeftPart(UriPartial.Authority) : string.Empty;
        return Task.FromResult(new OrdenCreada(ordenId, origen + RutaDeLaPagina + Uri.EscapeDataString(ordenId)));
    }

    public Task<OrdenConsultada?> ConsultarOrdenAsync(string accessToken, string ordenId, CancellationToken cancelacion)
    {
        FallarSiEstaCaida();
        if (!_ordenes.TryGetValue(ordenId, out var orden))
        {
            return Task.FromResult<OrdenConsultada?>(null);
        }

        lock (orden)
        {
            return Task.FromResult<OrdenConsultada?>(new OrdenConsultada(
                ordenId, orden.Status, orden.Detalle, orden.Referencia, orden.Monto, "PEN",
                orden.Status == "created" ? null : "SIMPAY" + ordenId[3..], orden.Status == "created" ? null : "credit_card"));
        }
    }

    public Task<CuentaDeMercadoPago?> VerificarCuentaAsync(string accessToken, CancellationToken cancelacion)
    {
        FallarSiEstaCaida();
        return Task.FromResult<CuentaDeMercadoPago?>(new CuentaDeMercadoPago(CuentaDeMercadoPago.Peru));
    }

    private void FallarSiEstaCaida()
    {
        if (Caida)
        {
            throw new PasarelaNoDisponibleException("Mercado Pago simulado no responde.");
        }
    }

    /// <summary>La orden creada, o nulo si no existe.</summary>
    public OrdenSimulada? Orden(string ordenId) => _ordenes.GetValueOrDefault(ordenId);

    /// <summary>Fija el resultado que verá la próxima consulta. Falso si la orden no existe o el resultado no se conoce.</summary>
    public bool Resolver(string ordenId, string resultado)
    {
        if (!_ordenes.TryGetValue(ordenId, out var orden))
        {
            return false;
        }

        (string Status, string Detalle)? estado = resultado switch
        {
            "aprobado" => ("processed", "accredited"),
            "rechazado" => ("failed", "rejected_by_issuer"),
            "pendiente" => ("processing", "in_process"),
            "reembolsado" => ("refunded", "refunded"),
            _ => null,
        };
        if (estado is null)
        {
            return false;
        }

        lock (orden)
        {
            (orden.Status, orden.Detalle) = estado.Value;
        }

        return true;
    }
}

/// <summary>Orden de la pasarela simulada; sin datos personales.</summary>
public sealed class OrdenSimulada(string referencia, decimal monto, string concepto, string urlDeRetorno)
{
    public string Referencia { get; } = referencia;

    public decimal Monto { get; } = monto;

    public string Concepto { get; } = concepto;

    public string UrlDeRetorno { get; } = urlDeRetorno;

    public string Status { get; set; } = "created";

    public string Detalle { get; set; } = "created";
}
