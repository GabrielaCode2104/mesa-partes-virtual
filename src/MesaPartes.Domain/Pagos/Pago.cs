using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Expedientes;

namespace MesaPartes.Domain.Pagos;

/// <summary>
/// Intento de pago de un expediente (FR-216 a FR-222; data-model.md <c>pagos.*</c>). El monto es siempre el costo congelado del
/// expediente y la moneda, soles: nunca un valor del cliente (FR-217). Transiciones: <c>pendiente → aprobado | rechazado</c>,
/// <c>rechazado → aprobado</c> y <c>aprobado → reembolsado</c>; no se retrocede, y un estado que haría retroceder deja el pago
/// como está y lo marca para revisión. No guarda ningún dato del pagador ni de su tarjeta.
/// </summary>
public sealed class Pago : IPerteneceAInstitucion
{
    private static readonly HashSet<(string Desde, string Hacia)> Permitidas =
    [
        (EstadoDePago.Pendiente, EstadoDePago.Aprobado),
        (EstadoDePago.Pendiente, EstadoDePago.Rechazado),
        (EstadoDePago.Rechazado, EstadoDePago.Aprobado),
        (EstadoDePago.Aprobado, EstadoDePago.Reembolsado),
    ];

    private Pago()
    {
    }

    public Guid Id { get; private set; }

    public Guid InstitucionId { get; private set; }

    public Guid ExpedienteId { get; private set; }

    public Dinero Monto { get; private set; }

    public string Moneda { get; private set; } = Dinero.Moneda;

    public string Estado { get; private set; } = EstadoDePago.Pendiente;

    public string Modo { get; private set; } = ModoDePago.Simulado;

    /// <summary><c>external_reference</c> de la orden (<see cref="ReferenciaDeExpediente"/>).</summary>
    public string Referencia { get; private set; } = string.Empty;

    /// <summary>Identificador de la orden de Mercado Pago; único por institución.</summary>
    public string? OrdenId { get; private set; }

    /// <summary>El <c>id</c> de <c>transactions.payments[]</c> de la orden, cuando existe.</summary>
    public string? PagoProveedorId { get; private set; }

    /// <summary><c>status/status_detail</c> de la orden tal cual, sin datos del pagador.</summary>
    public string? EstadoProveedor { get; private set; }

    /// <summary>Tipo de medio de pago (por ejemplo <c>credit_card</c>), sin ningún dato de la tarjeta.</summary>
    public string? MedioPago { get; private set; }

    public bool RequiereRevision { get; private set; }

    public bool RequiereReembolso { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset? AprobadoEn { get; private set; }

    /// <summary>Vigencia de la orden de Mercado Pago desde su creación (R-222): pasada, ya no se puede pagar.</summary>
    public static readonly TimeSpan VigenciaDeLaOrden = TimeSpan.FromHours(24);

    /// <summary>Dirección de la página de pago de la orden (T362, FR-277); no es un secreto ni lleva datos personales.</summary>
    public string? UrlDePago { get; private set; }

    /// <summary>Último cambio de estado (T362, FR-284); al crear es igual a <see cref="CreadoEn"/>.</summary>
    public DateTimeOffset EstadoCambiadoEn { get; private set; }

    /// <summary>
    /// El intento se puede seguir pagando (FR-277): está pendiente, tiene la dirección de su orden y la orden no venció (menos de
    /// <see cref="VigenciaDeLaOrden"/> desde su creación).
    /// </summary>
    public bool EstaVigente(DateTimeOffset ahora)
        => Estado == EstadoDePago.Pendiente && UrlDePago is not null && ahora < CreadoEn + VigenciaDeLaOrden;

    /// <summary>
    /// Olvida la dirección de pago de un intento pendiente cuya orden ya venció (T385, enmienda 10), para que deje de ocupar el
    /// índice único parcial de un solo pendiente con orden por expediente. Sigue <c>pendiente</c> por si llega una aprobación
    /// tardía. Devuelve verdadero si cambió algo.
    /// </summary>
    public bool OlvidarOrdenVencida(DateTimeOffset ahora)
    {
        if (Estado != EstadoDePago.Pendiente || UrlDePago is null || EstaVigente(ahora))
        {
            return false;
        }

        UrlDePago = null;
        return true;
    }

    /// <summary>
    /// Inicia un intento de pago de un expediente en <c>pendiente_pago</c> con costo (FR-216, FR-217). Error:
    /// <c>pago_no_pendiente</c> si el expediente no espera un pago.
    /// </summary>
    public static Resultado<Pago> Iniciar(Expediente expediente, string modo, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(expediente);
        if (!ModoDePago.Todos.Contains(modo))
        {
            throw new ArgumentException($"Modo de pago desconocido: {modo}.", nameof(modo));
        }

        if (expediente.Estado != EstadoDeExpediente.PendientePago || expediente.CostoCongelado.EsGratuito)
        {
            return Resultado.Fallo<Pago>(ErrorDeDominio.Conflicto("pago_no_pendiente", "Este expediente no tiene un pago pendiente."));
        }

        var id = Guid.CreateVersion7();
        return Resultado.Exito(new Pago
        {
            Id = id,
            InstitucionId = expediente.InstitucionId,
            ExpedienteId = expediente.Id,
            Monto = expediente.CostoCongelado,
            Moneda = Dinero.Moneda,
            Estado = EstadoDePago.Pendiente,
            Modo = modo,
            Referencia = ReferenciaDeExpediente.Desde(id),
            CreadoEn = ahora,
            EstadoCambiadoEn = ahora,
        });
    }

    /// <summary>Guarda la orden creada en el proveedor; un intento tiene una sola orden.</summary>
    public void AsignarOrden(string ordenId) => AsignarOrden(ordenId, null);

    /// <summary>Guarda la orden creada en el proveedor y la dirección de su página de pago (FR-277); una sola orden por intento.</summary>
    public void AsignarOrden(string ordenId, string? urlDePago)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ordenId);
        if (OrdenId is not null)
        {
            throw new InvalidOperationException("El pago ya tiene una orden.");
        }

        OrdenId = ordenId;
        UrlDePago = urlDePago;
    }

    /// <summary>
    /// Aplica el estado traducido de la orden consultada. Solo una transición permitida cambia el estado; repetir el mismo estado
    /// no cambia nada, y uno que haría retroceder deja el pago como está y lo marca para revisión. La marca de revisión no se
    /// quita nunca desde aquí.
    /// </summary>
    public CambioDePago Aplicar(EstadoTraducido traducido, string? estadoProveedor, string? pagoProveedorId, string? medioPago)
        => Aplicar(traducido, estadoProveedor, pagoProveedorId, medioPago, null);

    /// <inheritdoc cref="Aplicar(EstadoTraducido, string?, string?, string?)"/>
    public CambioDePago Aplicar(
        EstadoTraducido traducido, string? estadoProveedor, string? pagoProveedorId, string? medioPago, DateTimeOffset? ahora)
    {
        ArgumentNullException.ThrowIfNull(traducido);
        var anterior = Estado;

        EstadoProveedor = estadoProveedor ?? EstadoProveedor;
        PagoProveedorId = pagoProveedorId ?? PagoProveedorId;
        MedioPago = medioPago ?? MedioPago;
        RequiereRevision |= traducido.RequiereRevision;

        if (traducido.Estado == anterior)
        {
            return new CambioDePago(false, anterior, anterior);
        }

        if (!Permitidas.Contains((anterior, traducido.Estado)))
        {
            RequiereRevision = true;
            return new CambioDePago(false, anterior, anterior);
        }

        Estado = traducido.Estado;
        EstadoCambiadoEn = ahora ?? EstadoCambiadoEn;
        if (Estado == EstadoDePago.Aprobado)
        {
            AprobadoEn = ahora ?? AprobadoEn;
        }

        return new CambioDePago(true, anterior, Estado);
    }

    public void MarcarRequiereRevision() => RequiereRevision = true;

    /// <summary>Un segundo pago aprobado del mismo expediente o uno tardío queda para reembolsar (R-202, FR-265).</summary>
    public void MarcarRequiereReembolso() => RequiereReembolso = true;
}
