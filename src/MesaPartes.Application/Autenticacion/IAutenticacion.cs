using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Autenticacion;

/// <summary>Resultado de una contraseña correcta: la sesión creada y el paso que sigue (su estado).</summary>
public sealed record InicioDeSesion(SesionCreada Sesion, Guid UsuarioId, string Estado, string Rol);

/// <summary>Rol con el que una persona abre sesión; sale de su perfil (superadministrador, personal o administrado).</summary>
public interface IProveedorDeRoles
{
    Task<string> ObtenerRolAsync(Guid usuarioId, Guid? institucionId, bool esSuperadministrador, CancellationToken cancelacion);
}

/// <summary>
/// Inicio y cierre de sesión con DNI y contraseña y segundo factor (T063, FR-018, FR-020, FR-022, FR-023, FR-043). El error de
/// credenciales es siempre genérico (<c>credenciales_invalidas</c>): no revela si el DNI existe. Los intentos fallidos de
/// contraseña y de segundo factor cuentan para el bloqueo (5 intentos, 15 minutos). Cada intento queda en la auditoría.
/// </summary>
public interface IAutenticacion
{
    /// <summary>
    /// Contraseña correcta: crea la sesión <c>pendiente_segundo_factor</c> si la persona tiene segundo factor,
    /// <c>pendiente_configurar</c> si es personal o superadministrador sin él, o <c>activa</c>.
    /// Errores: <c>credenciales_invalidas</c> y <c>cuenta_bloqueada</c>.
    /// </summary>
    Task<Resultado<InicioDeSesion>> IniciarSesionAsync(string dni, string contrasena, string? direccionIp, CancellationToken cancelacion);

    /// <summary>Código de la aplicación autenticadora; activa la sesión. No acepta un paso de tiempo ya usado (FR-023).</summary>
    Task<Resultado> VerificarSegundoFactorAsync(Guid sesionId, Guid usuarioId, string codigo, string? direccionIp, CancellationToken cancelacion);

    /// <summary>
    /// Código de recuperación: se consume, el segundo factor queda desactivado y la sesión pasa a
    /// <c>pendiente_configurar</c> para configurarlo de nuevo (FR-023).
    /// </summary>
    Task<Resultado> UsarCodigoDeRecuperacionAsync(Guid sesionId, Guid usuarioId, string codigo, string? direccionIp, CancellationToken cancelacion);

    Task CerrarSesionAsync(Guid sesionId, Guid usuarioId, string? direccionIp, CancellationToken cancelacion);

    /// <summary>Nombres de la persona, para mostrarlos a ella misma.</summary>
    Task<string?> ObtenerNombresAsync(Guid usuarioId, CancellationToken cancelacion);
}
