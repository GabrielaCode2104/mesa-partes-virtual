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

        // T362 (FR-277): mientras el último intento siga pendiente con su orden vigente, se devuelve ese mismo intento y no se
        // crea otra orden, para que un segundo clic o una pestaña repetida no abran un segundo cobro.
        if (await repositorio.UltimoPagoAsync(expediente.Id, cancelacion) is { } ultimo && ultimo.EstaVigente(reloj.AhoraUtc))
        {
            return Resultado.Exito(new PagoIniciadoVista(ultimo.Id, ultimo.UrlDePago!, ultimo.Modo, ultimo.Monto.ToString(), Reutilizado: true));
        }

        if (credenciales?.AccessTokenEnClaro is not { Length: > 0 } token)
        {
            return Resultado.Fallo<PagoIniciadoVista>(ErroresDelModuloDos.Obtener("pagos_no_habilitados"));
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
        repositorio.Agregar(pago);
        auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.PagoIniciado, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = solicitanteId,
            ActorRol = Roles.Administrado,
            EntidadTipo = "pago",
            EntidadId = pago.Id,
        });
        await repositorio.GuardarCambiosAsync(cancelacion);
        return Resultado.Exito(new PagoIniciadoVista(pago.Id, orden.UrlDePago, pago.Modo, pago.Monto.ToString(), Reutilizado: false));
    }

    public async Task<Resultado<EstadoDelPagoVista>> ObtenerEstadoAsync(Guid solicitanteId, Guid expedienteId, CancellationToken cancelacion)
    {
        var expediente = await repositorio.ExpedienteDelSolicitanteAsync(expedienteId, solicitanteId, cancelacion);
        if (expediente is null)
        {
            return Resultado.Fallo<EstadoDelPagoVista>(NoExiste);
        }

        var pago = await repositorio.UltimoPagoAsync(expediente.Id, cancelacion);
        if (pago is null)
        {
            return Resultado.Exito(new EstadoDelPagoVista(SinPago, null, expediente.Estado, null, null, false));
        }

        var motivo = pago.Estado == EstadoDePago.Rechazado ? TraductorDeEstados.MotivoDeRechazo(DetalleDelProveedor(pago.EstadoProveedor)) : null;
        var constancia = await repositorio.ConstanciaDePagoAsync(expediente.Id, cancelacion);
        var tardio = pago.Estado == EstadoDePago.Aprobado && expediente.Estado == EstadoDeExpediente.Archivado;
        return Resultado.Exito(new EstadoDelPagoVista(pago.Estado, motivo, expediente.Estado, constancia, pago.Modo, tardio));
    }

    /// <summary>El <c>status_detail</c> de lo guardado como <c>status/status_detail</c>.</summary>
    private static string? DetalleDelProveedor(string? estadoProveedor)
    {
        var barra = estadoProveedor?.IndexOf('/', StringComparison.Ordinal) ?? -1;
        return barra < 0 ? estadoProveedor : estadoProveedor![(barra + 1)..];
    }
}
