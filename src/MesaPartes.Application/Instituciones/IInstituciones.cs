using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Instituciones;

/// <summary>Superadministrador que ejecuta una acción de plataforma; la dirección IP solo sirve para la huella de la auditoría.</summary>
public sealed record ActorDePlataforma(Guid UsuarioId, string? DireccionIp);

/// <summary>Primer administrador: solo nombres y correo; el DNI y el celular los completa la persona al activar (FR-001).</summary>
public sealed record NuevoAdministrador(string Nombres, string Correo);

/// <summary>Datos para registrar una institución y designar a su primer administrador.</summary>
public sealed record RegistroDeInstitucion(
    string Nombre, string Tipo, string Subdominio, string ColorInstitucional, NuevoAdministrador PrimerAdministrador);

/// <summary>Cambios de una institución; un valor nulo no se toca. El subdominio no se edita en esta entrega (FR-042 diferido).</summary>
public sealed record EdicionDeInstitucion(string? Nombre, string? Tipo, string? ColorInstitucional);

/// <summary>Esquema <c>InstitucionPlataforma</c> del contrato.</summary>
public sealed record InstitucionDePlataforma(
    Guid Id, string Nombre, string Tipo, string Subdominio, string Estado, bool TieneAdministrador, string? LogotipoUrl, string ColorInstitucional);

/// <summary>Esquema <c>InstitucionPublica</c> del contrato: lo único que ve quien no ha iniciado sesión (FR-004).</summary>
public sealed record IdentidadPublica(string Nombre, string Tipo, string Subdominio, string? LogotipoUrl, string ColorInstitucional);

/// <summary>Esquema <c>ListaInstituciones</c> del contrato.</summary>
public sealed record ListaDeInstituciones(IReadOnlyList<InstitucionDePlataforma> Instituciones, int SuperadministradoresActivos);

/// <summary>Motivo: <c>en_uso</c>, <c>reservado</c> o <c>formato_invalido</c>; nulo si está disponible.</summary>
public sealed record DisponibilidadDeSubdominio(bool Disponible, string? Motivo);

/// <summary>
/// Casos de uso de plataforma sobre las instituciones (T079, FR-001, FR-003, FR-004, FR-005, FR-036). Todo cambio queda en la
/// auditoría (acción, actor, entidad; nunca datos personales). El actor es siempre un superadministrador.
/// </summary>
public interface IInstituciones
{
    /// <summary>
    /// Registra la institución activa y designa a su primer administrador (le llega una invitación al correo). Errores:
    /// <c>subdominio_en_uso</c> (409), <c>subdominio_reservado</c>, <c>contraste_insuficiente</c> y <c>validacion</c> (422).
    /// </summary>
    Task<Resultado<InstitucionDePlataforma>> RegistrarAsync(RegistroDeInstitucion registro, ActorDePlataforma actor, CancellationToken cancelacion);

    /// <summary>
    /// Reenvía la invitación del primer administrador de una institución que aún no tiene administrador (T143, P042): invalida las
    /// anteriores sin usar y envía una nueva al correo indicado. Errores: <c>institucion_no_encontrada</c>, <c>institucion_no_disponible</c>
    /// (desactivada), <c>institucion_con_administrador</c> y <c>validacion</c>.
    /// </summary>
    Task<Resultado> ReenviarInvitacionDelAdministradorAsync(
        Guid id, NuevoAdministrador administrador, ActorDePlataforma actor, CancellationToken cancelacion);

    /// <summary>Edita nombre, tipo o color. Error <c>institucion_no_encontrada</c>.</summary>
    Task<Resultado<InstitucionDePlataforma>> EditarAsync(Guid id, EdicionDeInstitucion edicion, ActorDePlataforma actor, CancellationToken cancelacion);

    /// <summary>
    /// Sube o reemplaza el logotipo (PNG, JPEG o WebP de hasta 1 MB, validado por firma de bytes). El anterior se elimina a las 24 horas.
    /// Errores: <c>logotipo_formato_invalido</c>, <c>logotipo_dimensiones_invalidas</c>, <c>logotipo_proporcion_invalida</c>, <c>logotipo_demasiado_grande</c> e <c>institucion_no_encontrada</c>.
    /// </summary>
    Task<Resultado<InstitucionDePlataforma>> ReemplazarLogotipoAsync(
        Guid id, ReadOnlyMemory<byte> contenido, ActorDePlataforma actor, CancellationToken cancelacion);

    /// <summary>Desactiva la institución: revoca sus sesiones e invalida la caché. Error <c>institucion_ya_desactivada</c>.</summary>
    Task<Resultado> DesactivarAsync(Guid id, ActorDePlataforma actor, CancellationToken cancelacion);

    /// <summary>Reactiva la institución con sus datos intactos. Error <c>institucion_ya_activa</c>.</summary>
    Task<Resultado> ReactivarAsync(Guid id, ActorDePlataforma actor, CancellationToken cancelacion);

    Task<DisponibilidadDeSubdominio> ComprobarSubdominioAsync(string? valor, CancellationToken cancelacion);

    Task<ListaDeInstituciones> ListarAsync(CancellationToken cancelacion);

    /// <summary>Busca por texto en el nombre o el subdominio (2 a 100 caracteres). Error <c>validacion</c>.</summary>
    Task<Resultado<ListaDeInstituciones>> BuscarAsync(string? termino, int pagina, CancellationToken cancelacion);

    Task<Resultado<InstitucionDePlataforma>> ObtenerAsync(Guid id, CancellationToken cancelacion);

    /// <summary>Identidad pública de la institución del contexto de la solicitud (en caché 5 minutos, R-10).</summary>
    Task<Resultado<IdentidadPublica>> ObtenerIdentidadActualAsync(CancellationToken cancelacion);
}
