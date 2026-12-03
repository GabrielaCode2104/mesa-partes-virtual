namespace MesaPartes.Application.Pagos;

// Los puertos del pago viven en Application.Pagos y no en Application.Puertos: ese espacio es del módulo 1 y la regla 7 de
// arquitectura le prohíbe referenciar tipos del módulo 2.

/// <summary>
/// Puerto hacia Mercado Pago (R-201, R-222): crear una orden, consultarla y verificar una cuenta. El token de acceso <b>de la
/// institución</b> viaja en cada llamada; el adaptador no guarda credenciales. Solo <c>Infrastructure.Pagos</c> lo implementa
/// (cliente real o pasarela simulada de Development y Testing). Si el proveedor no responde, lanza
/// <see cref="PasarelaNoDisponibleException"/>.
/// </summary>
public interface IPasarelaDePagos
{
    /// <summary>Verdadero en la pasarela simulada (R-210); los pagos quedan en modo <c>simulado</c>.</summary>
    bool EsSimulada { get; }

    /// <summary>Crea la orden de Checkout Pro; la clave de idempotencia es el identificador del pago.</summary>
    Task<OrdenCreada> CrearOrdenAsync(string accessToken, SolicitudDeOrden solicitud, CancellationToken cancelacion);

    /// <summary>Consulta la orden; nulo si no existe para ese token.</summary>
    Task<OrdenConsultada?> ConsultarOrdenAsync(string accessToken, string ordenId, CancellationToken cancelacion);

    /// <summary>Verifica el token (<c>GET /users/me</c>); nulo si Mercado Pago no lo reconoce.</summary>
    Task<CuentaDeMercadoPago?> VerificarCuentaAsync(string accessToken, CancellationToken cancelacion);
}

/// <summary>Direcciones públicas de la institución que necesita el pago (R-202, R-222).</summary>
public interface IEnlacesDePago
{
    /// <summary>Retorno del navegador desde Mercado Pago (<c>/pago/retorno</c>); la pantalla ignora sus parámetros (FR-220).</summary>
    string RetornoDePago(string subdominio, Guid expedienteId);

    /// <summary>Dirección del webhook que se copia en el panel de Mercado Pago de la institución.</summary>
    string NotificacionDePago(string subdominio);
}
