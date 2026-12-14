using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Pagos;

namespace MesaPartes.Application.Pagos;

/// <summary>
/// Lo que se envía para crear la orden (R-201, R-222): referencia del intento, monto (el costo congelado), concepto (el nombre del
/// trámite), clave de idempotencia y dirección de retorno. <b>Sin datos personales</b> del solicitante ni del beneficiario.
/// </summary>
public sealed record SolicitudDeOrden(string Referencia, Dinero Monto, string Concepto, Guid ClaveDeIdempotencia, string UrlDeRetorno);

/// <summary>Orden creada: su identificador y la página de pago (<c>checkout_url</c>).</summary>
public sealed record OrdenCreada(string OrdenId, string UrlDePago);

/// <summary>Orden consultada (<c>GET /v1/orders/{id}</c>), con lo único que el sistema usa; sin datos del pagador.</summary>
public sealed record OrdenConsultada(
    string OrdenId, string? Status, string? StatusDetail, string? ExternalReference, decimal? TotalAmount, string? Currency,
    string? PagoProveedorId, string? MedioPago);

/// <summary>Cuenta de Mercado Pago del token (<c>site_id</c>; Perú es <c>MPE</c>).</summary>
public sealed record CuentaDeMercadoPago(string SiteId)
{
    public const string Peru = "MPE";
}

/// <summary>Mercado Pago no respondió o respondió con un error del servidor; no se cambió nada.</summary>
public sealed class PasarelaNoDisponibleException : Exception
{
    public PasarelaNoDisponibleException()
    {
    }

    public PasarelaNoDisponibleException(string message)
        : base(message)
    {
    }

    public PasarelaNoDisponibleException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Pago iniciado (contrato <c>PagoIniciado</c>); <paramref name="Reutilizado"/> si es el intento pendiente vigente (FR-277).</summary>
public sealed record PagoIniciadoVista(Guid PagoId, string UrlDePago, string Modo, string Monto, bool Reutilizado);

/// <summary>
/// Pago aprobado (contrato <c>PagoAprobado</c>, enmienda 9, FR-283): monto, fecha y hora de aprobación, medio en categorías simples
/// y número de operación de Mercado Pago. Sin datos de la tarjeta ni del pagador.
/// </summary>
public sealed record PagoAprobadoVista(string Monto, DateTimeOffset AprobadoEn, string Medio, string? NumeroOperacion)
{
    /// <summary>Los datos del pago si fue aprobado alguna vez; nulo si nunca se aprobó.</summary>
    public static PagoAprobadoVista? Desde(Pago? pago)
        => pago?.AprobadoEn is { } aprobadoEn
            ? new PagoAprobadoVista(pago.Monto.ToString(), aprobadoEn, MedioDePago.Traducir(pago.MedioPago), pago.PagoProveedorId)
            : null;
}

/// <summary>
/// Un intento de pago del historial del seguimiento (contrato <c>IntentoDePago</c>, enmienda 9, FR-284): su estado, el instante de
/// su último cambio (su creación si sigue pendiente) y, si fue rechazado, el motivo en lenguaje simple.
/// </summary>
public sealed record IntentoDePagoVista(string Estado, DateTimeOffset OcurridoEn, string? MotivoRechazo);

/// <summary>
/// Estado guardado del pago de un expediente (contrato <c>EstadoDePago</c>); <c>sin_pago</c> si no hubo intentos.
/// <paramref name="PagoAprobado"/> solo con el último intento aprobado (T369). <paramref name="Intentos"/> va del más reciente al
/// más antiguo y está vacío si no hubo intentos (T370).
/// </summary>
public sealed record EstadoDelPagoVista(
    string Estado, string? MotivoRechazo, string ExpedienteEstado, Guid? ConstanciaPagoId, string? Modo, bool PagoRecibidoConExpedienteArchivado,
    PagoAprobadoVista? PagoAprobado, IReadOnlyList<IntentoDePagoVista> Intentos);

/// <summary>Estado de las credenciales (contrato <c>EstadoDeCredenciales</c>): nunca el token ni el secreto.</summary>
public sealed record EstadoDeCredencialesVista(bool Configuradas, string Modo, string? TokenFin, DateTimeOffset? VerificadasEn, string UrlDeNotificacion);

/// <summary>Credenciales que escribe el administrador (contrato <c>CredencialesDePagoEntrada</c>).</summary>
public sealed record EntradaDeCredencialesDePago(string? AccessToken, string? WebhookSecret, string? Modo)
{
    /// <summary>Nunca muestra los valores.</summary>
    public override string ToString() => $"EntradaDeCredencialesDePago(modo={Modo})";
}

/// <summary>Lo que llega del webhook y se usa: <c>data.id</c> y <c>type</c> de la consulta y los encabezados de la firma.</summary>
public sealed record NotificacionDePago(string? DataId, string? Tipo, string? XSignature, string? XRequestId);

/// <summary>Resultado de procesar una notificación; el controlador lo traduce a 200, 401 o 503 (R-202).</summary>
public enum ResultadoDeNotificacion
{
    Aplicada,
    Duplicada,
    Ignorada,
    Discrepancia,
    FirmaInvalida,
    ProveedorNoDisponible,
}

/// <summary>Plantillas de mensajes de los pagos.</summary>
public static class PlantillasDePagos
{
    public const string PagoAprobado = "pago_aprobado";
}

/// <summary>Casos de uso del administrado: iniciar el pago y leer su estado guardado (FR-216 a FR-218, FR-220).</summary>
public interface IPagos
{
    Task<Resultado<PagoIniciadoVista>> IniciarAsync(Guid solicitanteId, Guid expedienteId, CancellationToken cancelacion);

    Task<Resultado<EstadoDelPagoVista>> ObtenerEstadoAsync(Guid solicitanteId, Guid expedienteId, CancellationToken cancelacion);
}

/// <summary>Procesa el webhook de Mercado Pago (FR-219, FR-221, FR-254).</summary>
public interface IProcesadorDeNotificacionesDePago
{
    Task<ResultadoDeNotificacion> ProcesarAsync(NotificacionDePago notificacion, CancellationToken cancelacion);

    /// <summary>
    /// «Actualizar estado» (T508, FR-321): consulta la orden a Mercado Pago de servidor a servidor con la credencial de la institución
    /// y aplica el resultado por el mismo procesamiento idempotente del webhook, sin firma porque nadie externo la envía. Devuelve
    /// <see cref="ResultadoDeNotificacion.ProveedorNoDisponible"/> si Mercado Pago no responde, sin cambiar nada.
    /// </summary>
    Task<ResultadoDeNotificacion> ReconsultarAsync(string ordenId, CancellationToken cancelacion);
}

/// <summary>Caso de uso del administrado: pedir que se consulte a Mercado Pago el estado de su pago (T508, FR-321).</summary>
public interface IReconsultaDePago
{
    /// <summary>
    /// Consulta y aplica el estado de la orden del último intento si sigue pendiente; devuelve el estado guardado después. Falla con
    /// <c>no_encontrado</c> si el expediente no es de la persona y con <c>pago_no_disponible</c> (503) si Mercado Pago no responde.
    /// </summary>
    Task<Resultado<EstadoDelPagoVista>> ReconsultarAsync(Guid solicitanteId, Guid expedienteId, CancellationToken cancelacion);
}

/// <summary>Credenciales de Mercado Pago de la institución (FR-223).</summary>
public interface ICredencialesDePago
{
    Task<Resultado<EstadoDeCredencialesVista>> ObtenerEstadoAsync(string actorRol, CancellationToken cancelacion);

    Task<Resultado<EstadoDeCredencialesVista>> GuardarAsync(
        Guid actorId, string actorRol, EntradaDeCredencialesDePago entrada, CancellationToken cancelacion);
}
