using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Autenticacion;

/// <summary>
/// Sesión de servidor tal como la ven la validación y la caché: nunca contiene el secreto de la cookie, solo su hash. No
/// lleva datos personales (R-10).
/// </summary>
public sealed record SesionDeUsuario(
    Guid Id,
    Guid UsuarioId,
    Guid? InstitucionId,
    string Rol,
    string Estado,
    string TokenHash,
    DateTimeOffset CreadaEn,
    DateTimeOffset UltimoUso,
    DateTimeOffset ExpiraInactividad,
    DateTimeOffset ExpiraAbsoluta);

/// <summary>Sesión recién creada; <see cref="Cookie"/> es el único momento en que el secreto existe en claro.</summary>
public sealed record SesionCreada(Guid SesionId, string Cookie, DateTimeOffset ExpiraAbsoluta);

/// <summary>Sesión revocada, para invalidar su entrada de caché.</summary>
public sealed record SesionRevocada(Guid Id, Guid? InstitucionId);

/// <summary>
/// Sesiones de servidor opacas (T061, R-03, FR-018, FR-045). La cookie lleva <c>{id}.{secreto de 256 bits}</c>; en la base
/// solo queda el hash del secreto. La validación usa HybridCache (30 s) y la revocación invalida la caché de inmediato.
/// </summary>
public interface ISesiones
{
    /// <summary>
    /// Crea una sesión con las vigencias del rol (R-03). Una sesión pendiente (<c>pendiente_segundo_factor</c> o
    /// <c>pendiente_configurar</c>) vive solo <c>DuracionDeSesionPendiente</c>.
    /// </summary>
    Task<SesionCreada> CrearAsync(
        Guid usuarioId, Guid? institucionId, string rol, string estadoInicial, CancellationToken cancelacion);

    /// <summary>
    /// Valida el valor de la cookie contra la institución del contexto de la solicitud: una sesión de otra institución, o de
    /// la plataforma en una institución y al revés, no es válida. Falla con <c>no_autenticado</c> si la cookie falta, está
    /// manipulada, venció (por inactividad o por duración máxima) o fue revocada.
    /// </summary>
    Task<Resultado<SesionDeUsuario>> ValidarAsync(string? cookie, CancellationToken cancelacion);

    /// <summary>Pasa una sesión pendiente a activa y renueva sus vigencias; falso si no estaba pendiente.</summary>
    Task<bool> ActivarAsync(Guid sesionId, CancellationToken cancelacion);

    /// <summary>
    /// Pasa una sesión <c>pendiente_segundo_factor</c> a <c>pendiente_configurar</c> (tras usar un código de recuperación,
    /// FR-023); falso si no estaba en ese estado.
    /// </summary>
    Task<bool> PasarAConfigurarAsync(Guid sesionId, CancellationToken cancelacion);

    /// <summary>Revoca una sesión.</summary>
    Task RevocarAsync(Guid sesionId, string motivo, CancellationToken cancelacion);

    /// <summary>Revoca las sesiones de un usuario (menos <paramref name="exceptoSesionId"/>); devuelve cuántas cerró.</summary>
    Task<int> RevocarDeUsuarioAsync(Guid usuarioId, Guid? exceptoSesionId, string motivo, CancellationToken cancelacion);

    /// <summary>Revoca todas las sesiones de una institución; devuelve cuántas cerró.</summary>
    Task<int> RevocarDeInstitucionAsync(Guid institucionId, string motivo, CancellationToken cancelacion);
}

/// <summary>Almacén de sesiones (Infrastructure, PostgreSQL). Cada operación se guarda por sí sola.</summary>
public interface ISesionesRepositorio
{
    Task AgregarAsync(SesionDeUsuario sesion, CancellationToken cancelacion);

    /// <summary>La sesión del contexto actual (por RLS y filtro de institución); incluye las revocadas.</summary>
    Task<SesionDeUsuario?> ObtenerAsync(Guid id, CancellationToken cancelacion);

    /// <summary>Registra actividad: <c>ultimo_uso</c> y la nueva expiración por inactividad.</summary>
    Task TocarAsync(Guid id, DateTimeOffset ahora, DateTimeOffset expiraInactividad, CancellationToken cancelacion);

    /// <summary>Pasa de pendiente a activa con vigencias nuevas; falso si no estaba pendiente.</summary>
    Task<bool> ActivarAsync(
        Guid id, DateTimeOffset ahora, DateTimeOffset expiraInactividad, DateTimeOffset expiraAbsoluta, CancellationToken cancelacion);

    /// <summary>Pasa de <c>pendiente_segundo_factor</c> a <c>pendiente_configurar</c>; falso si no estaba en ese estado.</summary>
    Task<bool> PasarAConfigurarAsync(Guid id, CancellationToken cancelacion);

    Task<IReadOnlyList<SesionRevocada>> RevocarAsync(Guid id, DateTimeOffset ahora, string motivo, CancellationToken cancelacion);

    Task<IReadOnlyList<SesionRevocada>> RevocarDeUsuarioAsync(
        Guid usuarioId, Guid? exceptoSesionId, DateTimeOffset ahora, string motivo, CancellationToken cancelacion);

    Task<IReadOnlyList<SesionRevocada>> RevocarDeInstitucionAsync(
        Guid institucionId, DateTimeOffset ahora, string motivo, CancellationToken cancelacion);
}
