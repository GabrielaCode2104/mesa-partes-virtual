using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Constancias;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Pagos;

namespace MesaPartes.Application.Pagos;

/// <summary>
/// Webhook de órdenes de Mercado Pago (FR-219, FR-221, FR-254, R-202, R-222). Orden de las comprobaciones: credenciales de la
/// institución del <c>Host</c>, encabezados y firma (si falla, nada se consulta ni se guarda, solo la auditoría); tipo de evento;
/// repetición exacta del mensaje; consulta de la orden con el token de la institución (si el proveedor no responde, no se guarda
/// nada para que su reintento se procese); referencia, orden, monto y moneda; y, en una transacción con el pago bloqueado, la
/// transición condicionada. Los efectos (expediente a revisión, plazo, constancia de pago, movimiento y aviso) solo los aplica la
/// ejecución que cambió el pago, y solo se confirman si el evento no existía.
/// </summary>
public sealed class ProcesadorDeNotificacionesDePago(
    IRepositorioDePagos repositorio,
    IPasarelaDePagos pasarela,
    ICalendarioInstitucional calendario,
    IGeneradorDeCodigosDeConstancia codigos,
    IBandejaDeSalida bandeja,
    IRegistroDeAuditoria auditoria,
    IContextoDeInstitucion contexto,
    IReloj reloj) : IProcesadorDeNotificacionesDePago
{
    /// <summary>Tipo de evento del tópico «Order (Mercado Pago)».</summary>
    public const string TipoOrden = "order";

    private const string EntidadPago = "pago";

    public async Task<ResultadoDeNotificacion> ProcesarAsync(NotificacionDePago notificacion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(notificacion);
        var ahora = reloj.AhoraUtc;

        // 1. Firma: sin credenciales no hay secreto con que validar; sin x-request-id falta un encabezado obligatorio (R-202).
        var credenciales = await repositorio.CredencialesAsync(cancelacion);
        if (credenciales?.WebhookSecretEnClaro is not { Length: > 0 } secreto)
        {
            return await RechazarAsync("sin_credenciales", cancelacion);
        }

        if (string.IsNullOrWhiteSpace(notificacion.XRequestId))
        {
            return await RechazarAsync("falta_encabezado", cancelacion);
        }

        var firma = FirmaDeWebhook.Validar(notificacion.XSignature, notificacion.XRequestId, notificacion.DataId, secreto, ahora);
        if (!firma.EsValida)
        {
            return await RechazarAsync(MotivoEnTexto(firma.Motivo), cancelacion);
        }

        var requestId = notificacion.XRequestId;
        if (string.IsNullOrWhiteSpace(notificacion.DataId))
        {
            return ResultadoDeNotificacion.Ignorada;
        }

        var ordenId = notificacion.DataId;

        // 2. Tipo de evento y repetición exacta del mensaje.
        if (await repositorio.EventoRegistradoAsync(ordenId, requestId, cancelacion))
        {
            return ResultadoDeNotificacion.Duplicada;
        }

        if (notificacion.Tipo is { } tipo && tipo != TipoOrden)
        {
            return await RegistrarSinCambiosAsync(ordenId, requestId, ResultadoDeEventoDePago.Ignorado, ResultadoDeNotificacion.Ignorada, ahora, cancelacion);
        }

        // 3. Consulta de la orden con el token de la institución; no se confía en el cuerpo del mensaje (FR-219).
        OrdenConsultada? orden;
        try
        {
            orden = await pasarela.ConsultarOrdenAsync(credenciales.AccessTokenEnClaro!, ordenId, cancelacion);
        }
        catch (PasarelaNoDisponibleException)
        {
            return ResultadoDeNotificacion.ProveedorNoDisponible;
        }

        return await AplicarLaOrdenAsync(orden, ordenId, requestId, ahora, cancelacion);
    }

    /// <summary>
    /// «Actualizar estado» (T508, FR-321): la misma consulta y el mismo procesamiento idempotente que el webhook, iniciados por el
    /// servidor a pedido del administrado. El identificador del mensaje sale del estado que informa Mercado Pago, así que repetir la
    /// consulta sin que cambie la orden es una repetición exacta y no aplica nada dos veces.
    /// </summary>
    public async Task<ResultadoDeNotificacion> ReconsultarAsync(string ordenId, CancellationToken cancelacion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ordenId);
        var ahora = reloj.AhoraUtc;
        var credenciales = await repositorio.CredencialesAsync(cancelacion);
        if (credenciales?.AccessTokenEnClaro is not { Length: > 0 } token)
        {
            return ResultadoDeNotificacion.Ignorada;
        }

        OrdenConsultada? orden;
        try
        {
            orden = await pasarela.ConsultarOrdenAsync(token, ordenId, cancelacion);
        }
        catch (PasarelaNoDisponibleException)
        {
            return ResultadoDeNotificacion.ProveedorNoDisponible;
        }

        var requestId = $"reconsulta:{orden?.Status}/{orden?.StatusDetail}";
        if (await repositorio.EventoRegistradoAsync(ordenId, requestId, cancelacion))
        {
            return ResultadoDeNotificacion.Duplicada;
        }

        return await AplicarLaOrdenAsync(orden, ordenId, requestId, ahora, cancelacion);
    }

    /// <summary>
    /// Pasos 3 y 4 del webhook, comunes con «Actualizar estado»: comprueba referencia, orden, monto y moneda y, en una transacción con
    /// el pago bloqueado, aplica la transición condicionada y sus efectos.
    /// </summary>
    private async Task<ResultadoDeNotificacion> AplicarLaOrdenAsync(
        OrdenConsultada? orden, string ordenId, string requestId, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        if (orden is null || !ReferenciaDeExpediente.TryLeer(orden.ExternalReference, out var pagoId))
        {
            return await RegistrarSinCambiosAsync(ordenId, requestId, ResultadoDeEventoDePago.Ignorado, ResultadoDeNotificacion.Ignorada, ahora, cancelacion);
        }

        // 4. Transacción con el pago bloqueado.
        await repositorio.IniciarTransaccionAsync(cancelacion);
        var pago = await repositorio.PagoParaActualizarAsync(pagoId, cancelacion);
        if (pago is null)
        {
            // Referencia de otra institución o desconocida: se ignora sin revelar si existe (FR-254).
            return await ConfirmarAsync(ordenId, requestId, ResultadoDeEventoDePago.Ignorado, ResultadoDeNotificacion.Ignorada, ahora, cancelacion);
        }

        if (pago.OrdenId != orden.OrdenId || pago.OrdenId != ordenId || orden.TotalAmount is not { } monto
            || !pago.Monto.CoincideCon(monto) || orden.Currency != Dinero.Moneda)
        {
            pago.MarcarRequiereRevision();
            Auditar(CatalogoDeAcciones.PagoWebhookDiscrepancia, ResultadoDeAuditoria.Fallo, pago.Id, "referencia_monto_o_moneda");
            return await ConfirmarAsync(ordenId, requestId, ResultadoDeEventoDePago.Discrepancia, ResultadoDeNotificacion.Discrepancia, ahora, cancelacion);
        }

        var traducido = TraductorDeEstados.DeOrden(orden.Status, orden.StatusDetail);
        var revisionAntes = pago.RequiereRevision;
        var cambio = pago.Aplicar(traducido, $"{orden.Status}/{orden.StatusDetail}", orden.PagoProveedorId, orden.MedioPago, ahora);
        if (pago.RequiereRevision && !revisionAntes)
        {
            Auditar(CatalogoDeAcciones.PagoRequiereRevision, ResultadoDeAuditoria.Exito, pago.Id, null);
        }

        var hayAvisos = false;
        if (cambio.CambioDeEstado)
        {
            hayAvisos = await AplicarEfectosAsync(pago, ahora, cancelacion);
        }

        var resultado = cambio.CambioDeEstado ? ResultadoDeEventoDePago.Aplicado : ResultadoDeEventoDePago.Duplicado;
        var devuelto = cambio.CambioDeEstado ? ResultadoDeNotificacion.Aplicada : ResultadoDeNotificacion.Duplicada;
        if (!await repositorio.ConfirmarConEventoAsync(EventoDePago.Registrar(contexto.InstitucionId, ordenId, requestId, resultado, ahora), cancelacion))
        {
            return ResultadoDeNotificacion.Duplicada; // otra ejecución confirmó el mismo mensaje primero: nada de esto se guardó
        }

        if (hayAvisos)
        {
            await bandeja.PublicarPendientesAsync(cancelacion);
        }

        return devuelto;
    }

    /// <summary>Efectos del cambio de estado; devuelve si encoló avisos.</summary>
    private async Task<bool> AplicarEfectosAsync(Pago pago, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        switch (pago.Estado)
        {
            case EstadoDePago.Rechazado:
                Auditar(CatalogoDeAcciones.PagoRechazado, ResultadoDeAuditoria.Exito, pago.Id, null);
                return false;
            case EstadoDePago.Aprobado:
                break;
            default:
                return false;
        }

        var expediente = await repositorio.ExpedienteParaActualizarAsync(pago.ExpedienteId, cancelacion)
            ?? throw new InvalidOperationException("El pago apunta a un expediente que no existe.");

        if (await repositorio.HayOtroPagoAprobadoAsync(expediente.Id, pago.Id, cancelacion))
        {
            // Dos pagos distintos del mismo expediente: el segundo queda para reembolsar (R-202, capa 3).
            pago.MarcarRequiereReembolso();
            Auditar(CatalogoDeAcciones.PagoAprobado, ResultadoDeAuditoria.Exito, pago.Id, "requiere_reembolso");
            return false;
        }

        var calendarioActual = await calendario.ObtenerAsync(cancelacion);
        var secuencia = await repositorio.SiguienteSecuenciaAsync(expediente.Id, cancelacion);
        var registrado = expediente.RegistrarPagoAprobado(ahora, calendarioActual.Horario, calendarioActual.DiasInhabiles, secuencia);
        if (registrado.EsFallo)
        {
            throw new InvalidOperationException($"No se pudo calcular el plazo del expediente: {registrado.Error!.Codigo}.");
        }

        if (registrado.Valor is not { } movimiento)
        {
            // El expediente ya no esperaba el pago (archivado): se registra sin reabrirlo (FR-265; los avisos llegan en el corte 7).
            pago.MarcarRequiereReembolso();
            Auditar(CatalogoDeAcciones.PagoTardioRegistrado, ResultadoDeAuditoria.Exito, pago.Id, expediente.Estado);
            return false;
        }

        repositorio.Agregar(movimiento);
        var contenido = new ContenidoDeConstancia(
            TipoDeConstancia.Pago, NumeroDeExpediente.Crear(expediente.Anio, expediente.Numero), ahora, contexto.InstitucionId,
            expediente.TramiteCongelado.Nombre, pago.Monto, codigos.Generar());
        repositorio.Agregar(Constancia.Emitir(contexto.InstitucionId, expediente.Id, contenido, pago.Id));
        Auditar(CatalogoDeAcciones.PagoAprobado, ResultadoDeAuditoria.Exito, pago.Id, null);

        var correo = await repositorio.CorreoDelSolicitanteAsync(expediente.SolicitanteId, cancelacion);
        if (string.IsNullOrWhiteSpace(correo))
        {
            return false;
        }

        bandeja.Encolar(CanalDeMensaje.Correo, PlantillasDePagos.PagoAprobado, correo, new Dictionary<string, string>
        {
            ["numero"] = expediente.NumeroVisible,
            ["tramite"] = expediente.TramiteCongelado.Nombre,
            ["monto"] = pago.Monto.ToString(),
            ["institucion"] = await repositorio.NombreDeInstitucionAsync(cancelacion),
        });
        return true;
    }

    private async Task<ResultadoDeNotificacion> RegistrarSinCambiosAsync(
        string ordenId, string requestId, string resultado, ResultadoDeNotificacion devuelto, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        await repositorio.IniciarTransaccionAsync(cancelacion);
        return await ConfirmarAsync(ordenId, requestId, resultado, devuelto, ahora, cancelacion);
    }

    private async Task<ResultadoDeNotificacion> ConfirmarAsync(
        string ordenId, string requestId, string resultado, ResultadoDeNotificacion devuelto, DateTimeOffset ahora, CancellationToken cancelacion)
        => await repositorio.ConfirmarConEventoAsync(EventoDePago.Registrar(contexto.InstitucionId, ordenId, requestId, resultado, ahora), cancelacion)
            ? devuelto
            : ResultadoDeNotificacion.Duplicada;

    /// <summary>Firma rechazada: solo un evento de auditoría con el motivo, sin el cuerpo ni los encabezados (R-202).</summary>
    private async Task<ResultadoDeNotificacion> RechazarAsync(string motivo, CancellationToken cancelacion)
    {
        auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.PagoWebhookRechazado, ResultadoDeAuditoria.Fallo)
        {
            EntidadTipo = "webhook_mercadopago",
            Motivo = motivo,
        });
        // T261: solo se guarda la auditoría; no hay otro cambio pendiente en este punto.
        await repositorio.GuardarCambiosAsync(cancelacion);
        return ResultadoDeNotificacion.FirmaInvalida;
    }

    private void Auditar(string accion, string resultado, Guid pagoId, string? motivo)
        => auditoria.Registrar(new SolicitudDeAuditoria(accion, resultado)
        {
            EntidadTipo = EntidadPago,
            EntidadId = pagoId,
            Motivo = motivo,
        });

    private static string MotivoEnTexto(MotivoDeRechazoDeFirma motivo) => motivo switch
    {
        MotivoDeRechazoDeFirma.FaltaEncabezado => "falta_encabezado",
        MotivoDeRechazoDeFirma.FormatoInvalido => "formato_invalido",
        MotivoDeRechazoDeFirma.FueraDeTolerancia => "fuera_de_tolerancia",
        _ => "firma_no_coincide",
    };
}
