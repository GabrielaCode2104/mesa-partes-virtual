using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Puertos;
using MesaPartes.Application.Tramites;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Pagos;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Pagos;

/// <summary>
/// Credenciales de Mercado Pago de la institución (FR-223, R-203). Solo el administrador de la institución las consulta o las
/// guarda (también lo comprueba el controlador). Antes de guardar se verifica el token con Mercado Pago y que la cuenta sea de
/// Perú; si no, no se guarda nada. Nunca se devuelven ni se auditan los valores.
/// </summary>
public sealed class ServicioDeCredencialesDePago(
    IRepositorioDePagos repositorio,
    IPasarelaDePagos pasarela,
    IEnlacesDePago enlaces,
    IRegistroDeAuditoria auditoria,
    IContextoDeInstitucion contexto,
    IReloj reloj) : ICredencialesDePago
{
    private static readonly ErrorDeDominio SinPermiso = ErrorDeDominio.Prohibido("sin_permiso", "No tiene permiso para esta acción.");

    public async Task<Resultado<EstadoDeCredencialesVista>> ObtenerEstadoAsync(string actorRol, CancellationToken cancelacion)
    {
        if (actorRol != Roles.AdministradorDeInstitucion)
        {
            return Resultado.Fallo<EstadoDeCredencialesVista>(SinPermiso);
        }

        return Resultado.Exito(await VistaAsync(await repositorio.CredencialesAsync(cancelacion), cancelacion));
    }

    public async Task<Resultado<EstadoDeCredencialesVista>> GuardarAsync(
        Guid actorId, string actorRol, EntradaDeCredencialesDePago entrada, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        if (actorRol != Roles.AdministradorDeInstitucion)
        {
            return Resultado.Fallo<EstadoDeCredencialesVista>(SinPermiso);
        }

        var invalidas = ErroresDelModuloDos.Obtener("credenciales_pago_invalidas");
        var creadas = CredencialesDePago.Crear(
            contexto.InstitucionId, entrada.Modo ?? string.Empty, entrada.AccessToken ?? string.Empty, entrada.WebhookSecret ?? string.Empty,
            actorId, reloj.AhoraUtc);
        if (creadas.EsFallo)
        {
            return Resultado.Fallo<EstadoDeCredencialesVista>(invalidas);
        }

        var credenciales = creadas.Valor;
        CuentaDeMercadoPago? cuenta;
        try
        {
            cuenta = await pasarela.VerificarCuentaAsync(credenciales.AccessTokenEnClaro!, cancelacion);
        }
        catch (PasarelaNoDisponibleException)
        {
            // P120: 503 pasarela_no_disponible; no se guardó nada y no hubo cambio que auditar.
            return Resultado.Fallo<EstadoDeCredencialesVista>(ErroresDelModuloDos.Obtener("pasarela_no_disponible"));
        }

        if (cuenta?.SiteId != CuentaDeMercadoPago.Peru)
        {
            // T263: el intento rechazado se audita y se guarda solo la auditoría (las credenciales no se tocan).
            Auditar(actorId, ResultadoDeAuditoria.Fallo, "credenciales_pago_invalidas");
            await repositorio.GuardarCambiosAsync(cancelacion);
            return Resultado.Fallo<EstadoDeCredencialesVista>(invalidas);
        }

        // T263: la auditoría se registra antes para que entre en el mismo guardado que las credenciales.
        Auditar(actorId, ResultadoDeAuditoria.Exito, credenciales.Modo);
        await repositorio.GuardarCredencialesAsync(credenciales, cancelacion);
        return Resultado.Exito(await VistaAsync(credenciales, cancelacion));
    }

    private void Auditar(Guid actorId, string resultado, string motivo)
        => auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.CredencialesPagoActualizadas, resultado)
        {
            ActorUsuarioId = actorId,
            ActorRol = Roles.AdministradorDeInstitucion,
            EntidadTipo = "credenciales_pago",
            EntidadId = contexto.InstitucionId,
            Motivo = motivo,
        });

    private async Task<EstadoDeCredencialesVista> VistaAsync(CredencialesDePago? credenciales, CancellationToken cancelacion)
    {
        var url = enlaces.NotificacionDePago(await repositorio.SubdominioAsync(cancelacion));
        return credenciales is null
            ? new EstadoDeCredencialesVista(false, ModoDePago.Prueba, null, null, url)
            : new EstadoDeCredencialesVista(true, credenciales.Modo, credenciales.TokenFin, credenciales.VerificadoEn, url);
    }
}
