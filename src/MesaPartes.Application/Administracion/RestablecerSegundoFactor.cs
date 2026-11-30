using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Administracion;

/// <summary>
/// Restablecimientos del segundo factor (T114, FR-023, FR-040): el administrador de la institución restablece el del personal y el
/// de un administrado que lo solicita; la plataforma, el del administrador de la institución. Ambos exigen que la persona lo tenga
/// activo, cierran sus sesiones y quedan en la auditoría con la referencia de la solicitud como motivo.
/// </summary>
public interface IRestablecimientosDeSegundoFactor
{
    /// <summary>
    /// Restablece el segundo factor del personal o de un administrado de la institución del contexto. Errores:
    /// <c>no_encontrado</c> (otra institución o inexistente), <c>accion_no_permitida</c> (administrador de la institución),
    /// <c>validacion</c> (falta la referencia de un administrado) y <c>sin_segundo_factor</c>.
    /// </summary>
    Task<Resultado> RestablecerDePersonalOAdministradoAsync(
        Guid actorId, Guid usuarioId, string? referenciaSolicitud, string? direccionIp, CancellationToken cancelacion);

    /// <summary>
    /// Restablece el segundo factor del administrador de una institución desde la plataforma, sin acceder a sus datos. Errores:
    /// <c>validacion</c> (falta la referencia), <c>no_encontrado</c> (la institución no existe o no tiene administrador) y
    /// <c>sin_segundo_factor</c>.
    /// </summary>
    Task<Resultado> RestablecerDeAdministradorAsync(
        Guid actorId, Guid institucionId, string? referenciaSolicitud, string? direccionIp, CancellationToken cancelacion);
}

/// <summary>Reglas puras de los restablecimientos del segundo factor (T114).</summary>
public static class ReglasDeRestablecimiento
{
    /// <summary>Longitud máxima de la referencia (el contrato y el motivo de la auditoría).</summary>
    public const int LongitudMaximaDeLaReferencia = 200;

    /// <summary>La referencia sin espacios en los extremos, o <c>null</c> si está vacía.</summary>
    public static string? NormalizarReferencia(string? referencia)
        => string.IsNullOrWhiteSpace(referencia) ? null : referencia.Trim();

    /// <summary>
    /// Reglas del administrador de la institución sobre una persona con el rol indicado. Devuelve el error o <c>null</c>: nunca
    /// aplica a un administrador de la institución ni a un superadministrador; un administrado exige la referencia; todas las
    /// referencias tienen un máximo de 200 caracteres.
    /// </summary>
    public static ErrorDeDominio? ValidarParaAdministradorDeInstitucion(string rolDeLaPersona, string? referencia)
    {
        if (rolDeLaPersona is Roles.AdministradorDeInstitucion or Roles.Superadministrador)
        {
            return ErrorDeDominio.Prohibido(
                "accion_no_permitida",
                "El segundo factor del administrador de la institución solo lo restablece la plataforma, a pedido formal de la institución.");
        }

        var normalizada = NormalizarReferencia(referencia);
        if (normalizada is null && rolDeLaPersona == Roles.Administrado)
        {
            return ReferenciaObligatoria;
        }

        return normalizada is { Length: > LongitudMaximaDeLaReferencia } ? ReferenciaMuyLarga : null;
    }

    /// <summary>Reglas de la plataforma: la referencia es obligatoria y de hasta 200 caracteres.</summary>
    public static ErrorDeDominio? ValidarParaPlataforma(string? referencia)
    {
        var normalizada = NormalizarReferencia(referencia);
        if (normalizada is null)
        {
            return ReferenciaObligatoria;
        }

        return normalizada.Length > LongitudMaximaDeLaReferencia ? ReferenciaMuyLarga : null;
    }

    /// <summary>
    /// Error (409) de la plataforma cuando la institución tiene varios administradores activos (T156, FR-040 d): no restablece a
    /// ninguno y remite a otro administrador de la institución.
    /// </summary>
    public static ErrorDeDominio VariosAdministradores => ErrorDeDominio.Conflicto(
        "varios_administradores",
        "La institución tiene varios administradores, así que la plataforma no restablece el segundo factor de ninguno. " +
        "Pida a otro administrador de la institución que lo haga desde su panel, en Personal.");

    /// <summary>
    /// Regla que aplica la función <c>restablecer_segundo_factor_de_administrador</c>: la plataforma solo restablece cuando la
    /// institución tiene un único administrador activo; con varios debe hacerlo otro administrador de la institución.
    /// </summary>
    public static bool ExigeQueLoHagaOtroAdministrador(int administradoresActivos) => administradoresActivos > 1;

    private static ErrorDeDominio ReferenciaObligatoria =>ErrorDeDominio.Validacion(
        "validacion", "Indique la referencia de la solicitud (por ejemplo, el número del documento o ticket de la persona o de la institución).");

    private static ErrorDeDominio ReferenciaMuyLarga => ErrorDeDominio.Validacion(
        "validacion", $"La referencia de la solicitud no puede tener más de {LongitudMaximaDeLaReferencia} caracteres.");
}
