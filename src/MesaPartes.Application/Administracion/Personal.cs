using System.Globalization;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Administracion;

/// <summary>
/// Un miembro del personal tal como lo entrega la API (esquema <c>PersonalResumen</c>). <see cref="Estado"/> es <c>invitado</c>,
/// <c>activo</c> o <c>de_baja</c>. Una invitación vigente de una persona sin cuenta aún no tiene usuario: su
/// <see cref="UsuarioId"/> es el identificador de la invitación y solo sirve para mostrarla (no admite modificar ni dar de baja).
/// <see cref="SegundoFactorActivo"/> (P076, FR-023) solo informa si la persona lo tiene activo; una invitación sin cuenta informa <c>false</c>.
/// <see cref="EsUsted"/> (P079, FR-028, FR-029) es <c>true</c> solo en la fila de la persona que consulta la lista.
/// </summary>
public sealed record PersonalVista(
    Guid UsuarioId, string Nombres, string Rol, Guid? AreaId, string? AreaNombre, string Estado, bool SegundoFactorActivo = false,
    bool EsUsted = false);

/// <summary>Marca con «Usted» la fila de la persona que consulta la lista de personal (P079, T164).</summary>
public static class MarcaDeUsted
{
    /// <summary>
    /// Marca la fila <b>activa</b> de <paramref name="actorId"/>. Una invitación pendiente de una cuenta existente comparte su
    /// identificador, pero no es la persona en funciones, por eso solo cuenta el estado <c>activo</c>.
    /// </summary>
    public static IReadOnlyList<PersonalVista> Marcar(IEnumerable<PersonalVista> personal, Guid actorId)
    {
        ArgumentNullException.ThrowIfNull(personal);
        return [.. personal.Select(p => p.UsuarioId == actorId && p.Estado == "activo" ? p with { EsUsted = true } : p)];
    }
}

/// <summary>Administrado encontrado por DNI para restablecerle el segundo factor (esquema <c>AdministradoEncontrado</c>).</summary>
public sealed record AdministradoEncontrado(Guid UsuarioId, string Nombres, string DniEnmascarado, bool SegundoFactorActivo);

/// <summary>
/// Personal de la institución del contexto (T123, FR-028, FR-029). Alta (invitación), modificación de rol y área, y baja con
/// revocación de sesiones; el perfil de administrado y la casilla se conservan. Cada cambio queda en la auditoría.
/// </summary>
public interface IPersonal
{
    /// <summary>
    /// Invitados vigentes, activos y de baja. Nombres y correos están cifrados y no se pueden ordenar en la base de datos: la lista se
    /// ordena en memoria, tras descifrar, con <see cref="OrdenDePersonal"/>.
    /// </summary>
    Task<IReadOnlyList<PersonalVista>> ListarAsync(Guid actorId, CancellationToken cancelacion);

    /// <summary>Invita a una persona. Errores: <c>validacion</c> (datos, rol, área inexistente o desactivada).</summary>
    Task<Resultado<PersonalVista>> InvitarAsync(
        Guid actorId, string? nombres, string? correo, string? rol, Guid? areaId, string? direccionIp, CancellationToken cancelacion);

    /// <summary>Cambia rol y área. Errores: <c>no_encontrado</c> y <c>validacion</c>.</summary>
    Task<Resultado<PersonalVista>> ModificarAsync(
        Guid actorId, Guid usuarioId, string? rol, Guid? areaId, string? direccionIp, CancellationToken cancelacion);

    /// <summary>Da de baja y revoca las sesiones. Error: <c>no_encontrado</c> (otra institución, inexistente o sin perfil de personal).</summary>
    Task<Resultado> DarDeBajaAsync(Guid actorId, Guid usuarioId, string? direccionIp, CancellationToken cancelacion);
}

/// <summary>
/// Búsqueda de un administrado por DNI exacto, solo para restablecerle el segundo factor (T123, FR-023). Cada búsqueda queda en la
/// auditoría, también la que no encuentra a nadie, sin guardar el DNI.
/// </summary>
public interface IBusquedaDeAdministrados
{
    /// <summary>Errores: <c>validacion</c> (formato del DNI) y <c>no_encontrado</c> (inexistente u otra institución).</summary>
    Task<Resultado<AdministradoEncontrado>> BuscarAsync(Guid actorId, string? dni, string? direccionIp, CancellationToken cancelacion);
}

/// <summary>Orden de la lista de personal: por nombres, sin distinguir mayúsculas ni tildes, y luego por rol e identificador.</summary>
public static class OrdenDePersonal
{
    // Comparación de cultura es-PE sin distinguir mayúsculas ni tildes (los nombres ya están descifrados en memoria).
    private static readonly CompareInfo Comparador = CultureInfo.GetCultureInfo("es-PE").CompareInfo;

    private const CompareOptions Opciones = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    public static IReadOnlyList<PersonalVista> Ordenar(IEnumerable<PersonalVista> personal)
    {
        ArgumentNullException.ThrowIfNull(personal);
        return [.. personal
            .OrderBy(p => p.Nombres, Comparer<string>.Create((a, b) => Comparador.Compare(a, b, Opciones)))
            .ThenBy(p => p.Rol, StringComparer.Ordinal)
            .ThenBy(p => p.UsuarioId)];
    }
}

/// <summary>Reglas de acceso del personal según su perfil (T123, FR-028, FR-029).</summary>
public static class ReglasDeAccesoDelPersonal
{
    /// <summary>
    /// Rol con el que abre sesión la persona: el del perfil si está activo; sin perfil, invitado o de baja, administrado.
    /// </summary>
    public static string RolEfectivo(EstadoDePerfil? estadoDelPerfil, string? rolDelPerfil)
        => estadoDelPerfil == EstadoDePerfil.Activo && rolDelPerfil is not null ? rolDelPerfil : Roles.Administrado;

    /// <summary>
    /// Una persona dada de baja no inicia sesión como personal. Si conserva su casilla (perfil de administrado) sigue entrando como
    /// administrado; si no la tiene, no entra.
    /// </summary>
    public static bool PuedeIniciarSesion(EstadoDePerfil? estadoDelPerfil, bool tieneCasilla)
        => estadoDelPerfil != EstadoDePerfil.DeBaja || tieneCasilla;
}

/// <summary>Reglas de la activación de una invitación dirigida a una cuenta que ya existe (T123, FR-048).</summary>
public static class ReglasDeActivacionDeCuentaExistente
{
    /// <summary>
    /// Devuelve el error o <c>null</c>: sin sesión activa, <c>no_autenticado</c> (401); con la sesión de otra cuenta, o si el correo de
    /// la invitación no coincide con el correo verificado de la cuenta, <c>invitacion_no_corresponde</c> (403).
    /// </summary>
    public static ErrorDeDominio? Evaluar(Guid? usuarioDeLaSesionActiva, Guid cuentaDeLaInvitacion, bool correoCoincide, bool correoVerificado)
    {
        if (usuarioDeLaSesionActiva is null)
        {
            return ErrorDeDominio.NoAutenticado("no_autenticado", "Inicie sesión con su cuenta para activar la invitación.");
        }

        return usuarioDeLaSesionActiva != cuentaDeLaInvitacion || !correoCoincide || !correoVerificado
            ? ErrorDeDominio.Prohibido(
                "invitacion_no_corresponde",
                "Esta invitación no corresponde a su cuenta. Inicie sesión con la cuenta a la que se envió o pida una invitación nueva a su institución.")
            : null;
    }
}

/// <summary>Reglas de la búsqueda de administrados por DNI (T123, FR-023).</summary>
public static class ReglasDeBusquedaDeAdministrados
{
    /// <summary>Error <c>validacion</c> si el DNI no tiene exactamente 8 dígitos; <c>null</c> si es válido.</summary>
    public static ErrorDeDominio? ValidarDni(string? dni)
        => dni is { Length: 8 } && dni.All(char.IsAsciiDigit)
            ? null
            : ErrorDeDominio.Validacion("validacion", "El DNI debe tener exactamente 8 dígitos. Revíselo e inténtelo de nuevo.");
}
