using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Cuenta;

/// <summary>Datos para configurar la aplicación autenticadora: la clave para teclearla y el URI <c>otpauth://</c> del código QR.</summary>
public sealed record ConfiguracionDeSegundoFactor(string ClaveManual, string UriOtpauth);

/// <summary>
/// Configuración del segundo factor de la propia cuenta (T063, FR-021, FR-022, FR-023). La clave del autenticador se guarda
/// cifrada; los 10 códigos de recuperación se entregan una sola vez, al confirmar, y se guardan como índice HMAC.
/// </summary>
public interface ISegundoFactorDeCuenta
{
    /// <summary>
    /// Genera una clave nueva. Falla con <c>accion_no_permitida</c> si el segundo factor ya está activo (no se reemplaza sin
    /// pasar por la recuperación).
    /// </summary>
    Task<Resultado<ConfiguracionDeSegundoFactor>> IniciarConfiguracionAsync(Guid usuarioId, CancellationToken cancelacion);

    /// <summary>
    /// Confirma con un código de la aplicación: activa el segundo factor, entrega los 10 códigos de recuperación y, si
    /// <paramref name="sesionId"/> es una sesión pendiente de configurar, la activa. Error: <c>codigo_invalido</c>.
    /// </summary>
    Task<Resultado<IReadOnlyList<string>>> ConfirmarAsync(
        Guid usuarioId, Guid? sesionId, string codigo, string? direccionIp, CancellationToken cancelacion);

    /// <summary>
    /// Desactiva el segundo factor (T113, FR-021, FR-022): borra la clave del autenticador y los códigos de recuperación. Exige la
    /// contraseña actual y un código de la aplicación. Errores: <c>segundo_factor_obligatorio</c> (el personal y el
    /// superadministrador no pueden desactivarlo), <c>credenciales_invalidas</c> y <c>codigo_invalido</c>; con cualquiera de ellos
    /// el segundo factor sigue activo.
    /// </summary>
    Task<Resultado> DesactivarAsync(
        Guid usuarioId, string rol, string contrasenaActual, string codigo, string? direccionIp, CancellationToken cancelacion);
}
