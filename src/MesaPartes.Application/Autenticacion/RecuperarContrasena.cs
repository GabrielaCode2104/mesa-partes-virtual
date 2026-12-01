using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Autenticacion;

/// <summary>
/// Recuperación de contraseña con un enlace enviado al correo (T112, FR-019). La solicitud responde siempre igual, exista o no el
/// correo; el enlace vale 30 minutos y es de un solo uso (<see cref="TokenDeRecuperacion"/>). Al restablecer se cierran todas las
/// sesiones de la cuenta y se levanta el bloqueo por intentos fallidos.
/// </summary>
public interface IRecuperacionDeContrasena
{
    /// <summary>
    /// Si el correo es de una cuenta activa de la institución del contexto, le envía el enlace. No devuelve nada ni falla en
    /// ningún caso por el correo: así no revela si la cuenta existe.
    /// </summary>
    Task SolicitarAsync(string correo, string? direccionIp, CancellationToken cancelacion);

    /// <summary>
    /// Crea la contraseña nueva con el token del enlace. Errores: <c>token_invalido</c> (inventado, manipulado, vencido, ya usado o
    /// de otra institución) y <c>contrasena_insegura</c> (el mismo enlace sirve para reintentar).
    /// </summary>
    Task<Resultado> RestablecerAsync(string token, string contrasenaNueva, string? direccionIp, CancellationToken cancelacion);
}
