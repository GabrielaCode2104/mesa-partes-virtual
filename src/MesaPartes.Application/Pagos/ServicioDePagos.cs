using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Puertos;
using MesaPartes.Application.Tramites;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Pagos;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Pagos;

/// <summary>
/// Iniciar el pago y leer su estado guardado (FR-216 a FR-218, FR-220). El monto, la moneda y el trámite salen siempre del
/// expediente: el caso de uso no recibe ninguno de ellos. El pago se guarda solo después de crear la orden; si Mercado Pago no
/// responde, no queda nada guardado y se devuelve <c>pasarela_no_disponible</c> (503, P120).
/// </summary>
public sealed class ServicioDePagos(
    IRepositorioDePagos repositorio,
    IPasarelaDePagos pasarela,
    IEnlacesDePago enlaces,
    IRegistroDeAuditoria auditoria,
    IReloj reloj) : IPagos
{
    /// <summary>Estado del contrato cuando el expediente aún no tiene intentos de pago.</summary>
    public const string SinPago = "sin_pago";

    private static readonly ErrorDeDominio NoExiste = ErrorDeDominio.NoEncontrado("no_encontrado", "El expediente no existe.");
    private static readonly ErrorDeDominio InstitucionDesactivada = ErrorDeDominio.Conflicto(
        "institucion_no_disponible", "La institución no está disponible. No puede pagar en línea por ahora.");

    public async Task<Resultado<PagoIniciadoVista>> IniciarAsync(Guid solicitanteId, Guid expedienteId, CancellationToken cancelacion)
    {
        var expediente = await repositorio.ExpedienteDelSolicitanteAsync(expedienteId, solicitanteId, cancelacion);
        if (expediente is null)
        {
            return Resultado.Fallo<PagoIniciadoVista>(NoExiste);
        }

        if (!await repositorio.InstitucionActivaAsync(cancelacion))
        {
            return Resultado.Fallo<PagoIniciadoVista>(InstitucionDesactivada);
        }

        var credenciales = await repositorio.CredencialesAsync(cancelacion);
        var modo = pasarela.EsSimulada ? ModoDePago.Simulado : credenciales?.Modo ?? ModoDePago.Prueba;
        var iniciado = Pago.Iniciar(expediente, modo, reloj.AhoraUtc);
        if (iniciado.EsFallo)
        {
            return Resultado.Fallo<PagoIniciadoVista>(ErroresDelModuloDos.Obtener(iniciado.Error!.Codigo));
        }

        // T362 (FR-277): mientras el intento pendiente siga con su orden vigente, se devuelve ese mismo intento y no se crea otra
        // orden, para que un segundo clic o una pestaña repetida no abran un segundo cobro. La base admite uno solo (T385).
        var pendiente = await repositorio.PendienteConOrdenAsync(expediente.Id, cancelacion);
        if (pendiente is not null && pendiente.EstaVigente(reloj.AhoraUtc))
        {
            return Resultado.Exito(Reutilizado(pendiente));
        }

        if (credenciales?.AccessTokenEnClaro is not { Length: > 0 } token)
        {
            return Resultado.Fallo<PagoIniciadoVista>(ErroresDelModuloDos.Obtener("pagos_no_habilitados"));
        }

        // T385: el pendiente vencido deja el índice único antes de guardar el nuevo; se guarda aparte porque un mismo guardado
        // no garantiza que la actualización vaya antes que la inserción.
        if (pendiente is not null && pendiente.OlvidarOrdenVencida(reloj.AhoraUtc))
        {
            await repositorio.GuardarCambiosAsync(cancelacion);
        }

        var pago = iniciado.Valor;
        var subdominio = await repositorio.SubdominioAsync(cancelacion);
        OrdenCreada orden;
        try
        {
            orden = await pasarela.CrearOrdenAsync(token, new SolicitudDeOrden(
                pago.Referencia, pago.Monto, expediente.TramiteCongelado.Nombre, pago.Id, enlaces.RetornoDePago(subdominio, expediente.Id)), cancelacion);
        }
        catch (PasarelaNoDisponibleException)
        {
            // P120: 503 pasarela_no_disponible; no se guardó nada y la persona puede reintentar.
            return Resultado.Fallo<PagoIniciadoVista>(ErroresDelModuloDos.Obtener("pasarela_no_disponible"));
        }

        pago.AsignarOrden(orden.OrdenId, orden.UrlDePago);
        auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.PagoIniciado, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = solicitanteId,
            ActorRol = Roles.Administrado,
            EntidadTipo = "pago",
            EntidadId = pago.Id,
        });
        if (await repositorio.GuardarIntentoNuevoAsync(pago, cancelacion))
        {
            return Resultado.Exito(new PagoIniciadoVista(pago.Id, orden.UrlDePago, pago.Modo, pago.Monto.ToString(), Reutilizado: false));
        }

        // T385 (enmienda 10): otra solicitud simultánea guardó su intento primero. Se devuelve el ganador; la orden recién creada
        // no se guarda ni se muestra y vence sola. Si el ganador ya no está pendiente (se aprobó entre medio), ya no hay pago
        // que iniciar.
        var ganador = await repositorio.PendienteConOrdenAsync(expediente.Id, cancelacion);
        return ganador is null
            ? Resultado.Fallo<PagoIniciadoVista>(ErroresDelModuloDos.Obtener("pago_no_pendiente"))
            : Resultado.Exito(Reutilizado(ganador));
    }

    private static PagoIniciadoVista Reutilizado(Pago pago)
        => new(pago.Id, pago.UrlDePago!, pago.Modo, pago.Monto.ToString(), Reutilizado: true);

    public async Task<Resultado<EstadoDelPagoVista>> ObtenerEstadoAsync(Guid solicitanteId, Guid expedienteId, CancellationToken cancelacion)
    {
        var expediente = await repositorio.ExpedienteDelSolicitanteAsync(expedienteId, solicitanteId, cancelacion);
        if (expediente is null)
        {
            return Resultado.Fallo<EstadoDelPagoVista>(NoExiste);
        }

        // T370: todos los intentos, del más reciente al más antiguo; el primero es el último intento.
        var intentos = await repositorio.IntentosAsync(expediente.Id, cancelacion);
        var pago = intentos.Count == 0 ? null : intentos[0];
        if (pago is null)
        {
            return Resultado.Exito(new EstadoDelPagoVista(SinPago, null, expediente.Estado, null, null, false, null, []));
        }

        var constancia = await repositorio.ConstanciaDePagoAsync(expediente.Id, cancelacion);
        var tardio = pago.Estado == EstadoDePago.Aprobado && expediente.Estado == EstadoDeExpediente.Archivado;
        var aprobado = pago.Estado == EstadoDePago.Aprobado ? PagoAprobadoVista.Desde(pago) : null;
        return Resultado.Exito(new EstadoDelPagoVista(
            pago.Estado, Motivo(pago), expediente.Estado, constancia, pago.Modo, tardio, aprobado,
            [.. intentos.Select(i => new IntentoDePagoVista(i.Estado, i.EstadoCambiadoEn, Motivo(i)))]));
    }

    /// <summary>El motivo de un rechazo en lenguaje simple; nulo si el intento no está rechazado.</summary>
    private static string? Motivo(Pago pago)
        => pago.Estado == EstadoDePago.Rechazado ? TraductorDeEstados.MotivoDeRechazo(DetalleDelProveedor(pago.EstadoProveedor)) : null;

    /// <summary>El <c>status_detail</c> de lo guardado como <c>status/status_detail</c>.</summary>
    private static string? DetalleDelProveedor(string? estadoProveedor)
    {
        var barra = estadoProveedor?.IndexOf('/', StringComparison.Ordinal) ?? -1;
        return barra < 0 ? estadoProveedor : estadoProveedor![(barra + 1)..];
    }
}
