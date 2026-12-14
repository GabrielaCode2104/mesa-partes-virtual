using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Administracion;

/// <summary>Datos públicos de la institución que se muestran al consultar una invitación.</summary>
public sealed record IdentidadPublicaDeInstitucion(string Nombre, string Tipo, string Subdominio, string ColorInstitucional);

/// <summary>Invitación nueva de personal. <see cref="Rol"/> es uno de <c>mesa_partes</c>, <c>responsable_area</c>, <c>director</c> o <c>administrador_institucion</c>.</summary>
public sealed record NuevaInvitacion(string Rol, string Nombres, string Correo, Guid? AreaId, Guid CreadaPor);

/// <summary>Invitación creada: el token en claro existe solo aquí y en el enlace enviado.</summary>
public sealed record InvitacionCreada(Guid Id, string Token);

/// <summary>Datos mínimos de una invitación vigente (esquema <c>Invitacion</c> del contrato).</summary>
public sealed record DatosDeInvitacion(
    IdentidadPublicaDeInstitucion? Institucion,
    string Rol,
    string Nombres,
    string CorreoEnmascarado,
    bool RequiereDatosPersonales,
    bool RequiereSesion);

/// <summary>Respuesta de <c>POST /invitaciones/codigos</c>: el correo enmascarado y la espera para reenviar (enmienda 30, sin celular).</summary>
public sealed record CodigosEnviados(string CorreoEnmascarado, int ReenviarEnSegundos);

/// <summary>Cuerpo de <c>POST /invitaciones/activar</c> para una persona sin cuenta (enmienda 30: sin celular ni código del celular).</summary>
public sealed record ActivacionDeInvitacion(string Token, string? Dni, string? Contrasena, string? CodigoCorreo);

/// <summary>Sesión <c>activa</c> con la que se pide activar una invitación para una cuenta que ya existe (FR-048).</summary>
public sealed record SesionDeActivacion(Guid UsuarioId, Guid SesionId);

/// <summary>Una persona a invitar como superadministrador inicial.</summary>
public sealed record SuperadministradorInicial(string Nombres, string Correo);

/// <summary>
/// Núcleo de invitaciones para cuentas nuevas (T065, FR-001, FR-028, FR-044, P026). El contexto de la solicitud decide la
/// tabla: en una institución, <c>invitaciones</c>; en la plataforma, <c>invitaciones_plataforma</c> (superadministradores).
/// El token llega siempre en el cuerpo, nunca en la ruta ni en la consulta, y solo se guarda su hash.
/// </summary>
public interface IInvitaciones
{
    /// <summary>Crea una invitación de personal en la institución del contexto y envía su enlace al correo.</summary>
    Task<Resultado<InvitacionCreada>> CrearAsync(NuevaInvitacion invitacion, CancellationToken cancelacion);

    /// <summary>Consulta una invitación vigente. Falla con <c>invitacion_invalida</c> si no existe, está usada o venció.</summary>
    Task<Resultado<DatosDeInvitacion>> ConsultarAsync(string token, CancellationToken cancelacion);

    /// <summary>
    /// Envía un código al correo de la invitación (enmienda 30: el único, con el canal SMS encendido o apagado). Errores:
    /// <c>invitacion_invalida</c>, <c>validacion</c>, <c>dni_ya_registrado</c> y <c>demasiadas_solicitudes</c>.
    /// </summary>
    Task<Resultado<CodigosEnviados>> EnviarCodigosAsync(string token, string dni, string? direccionIp, CancellationToken cancelacion);

    /// <summary>
    /// Activa la invitación de una persona sin cuenta. En una institución verifica el código del correo; en la plataforma no hay
    /// códigos. La cuenta queda con el correo verificado y sin celular (enmienda 30), y la sesión nace <c>pendiente_configurar</c>
    /// (segundo factor obligatorio).
    /// </summary>
    Task<Resultado<InicioDeSesion>> ActivarAsync(ActivacionDeInvitacion activacion, string? direccionIp, CancellationToken cancelacion);

    /// <summary>
    /// Activa la invitación con la sesión activa de quien la pide (T123, FR-048). Para una persona sin cuenta equivale a
    /// <see cref="ActivarAsync"/>. Para una cuenta que ya existe agrega el perfil de personal solo si la sesión es de esa cuenta y el
    /// correo de la invitación es el correo verificado de la cuenta; si no, falla con <c>no_autenticado</c> (sin sesión) o
    /// <c>invitacion_no_corresponde</c>, sin agregar ningún perfil y con el rechazo en la auditoría. La sesión de la cuenta se
    /// reemplaza por una nueva con el rol de personal.
    /// </summary>
    Task<Resultado<InicioDeSesion>> ActivarConSesionAsync(
        ActivacionDeInvitacion activacion, SesionDeActivacion? sesionDeQuienActiva, string? direccionIp, CancellationToken cancelacion);

    /// <summary>
    /// Comando de configuración inicial (contexto de plataforma): crea las invitaciones de los superadministradores iniciales
    /// solo si no existe ninguno. Error <c>configuracion_inicial_ya_realizada</c> si ya existe alguno.
    /// </summary>
    Task<Resultado<IReadOnlyList<InvitacionCreada>>> CrearInvitacionesInicialesAsync(
        IReadOnlyList<SuperadministradorInicial> personas, CancellationToken cancelacion);
}

/// <summary>Piezas puras de las invitaciones: token, hash y enmascarado.</summary>
public static partial class ReglasDeInvitaciones
{
    /// <summary>Vigencia de una invitación (R-06).</summary>
    public static readonly TimeSpan Vigencia = TimeSpan.FromHours(72);

    /// <summary>Token de un solo uso de 256 bits en base64url.</summary>
    public static string GenerarToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    /// <summary>Hash SHA-256 en base64url del token; es lo único que se guarda.</summary>
    public static string HashDelToken(string token)
        => Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Un token con otro formato no se busca en la base de datos.</summary>
    public static bool TieneFormatoDeToken(string? token) => token is { Length: >= 16 and <= 512 } && FormatoDeToken().IsMatch(token);

    /// <summary>Un correo con forma válida: sin espacios, con arroba y un dominio con punto.</summary>
    public static bool EsCorreoValido(string? correo) => correo is not null && FormatoDeCorreo().IsMatch(correo);

    /// <summary><c>r*********@ejemplo.pe</c>: primera letra y dominio.</summary>
    public static string EnmascararCorreo(string correo)
    {
        var arroba = correo.IndexOf('@', StringComparison.Ordinal);
        return arroba <= 0 ? "***" : $"{correo[0]}{new string('*', Math.Min(arroba - 1, 8))}{correo[arroba..]}";
    }

    /// <summary><c>*** *** 321</c>: solo los tres últimos dígitos.</summary>
    public static string EnmascararCelular(string celular)
        => celular.Length >= 3 ? $"*** *** {celular[^3..]}" : "***";

    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex FormatoDeToken();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[A-Za-z]{2,}$")]
    private static partial Regex FormatoDeCorreo();
}

/// <summary>Análisis de <c>Plataforma:SuperadministradoresIniciales</c> (R-19).</summary>
public static partial class ConfiguracionInicial
{
    public const string NombrePorDefecto = "Superadministrador";

    /// <summary>
    /// Exactamente dos correos distintos y válidos, separados por coma; cada uno puede ir como <c>Nombres Apellidos &lt;correo&gt;</c>.
    /// Error <c>configuracion_invalida</c>.
    /// </summary>
    public static Resultado<IReadOnlyList<SuperadministradorInicial>> Analizar(string? configuracion)
    {
        var personas = new List<SuperadministradorInicial>();
        foreach (var entrada in (configuracion ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var coincidencia = ConNombre().Match(entrada);
            var correo = (coincidencia.Success ? coincidencia.Groups["correo"].Value : entrada).Trim();
            var nombres = coincidencia.Success ? coincidencia.Groups["nombres"].Value.Trim() : NombrePorDefecto;
            if (!CorreoValido().IsMatch(correo))
            {
                return Invalida();
            }

            personas.Add(new SuperadministradorInicial(nombres.Length == 0 ? NombrePorDefecto : nombres, correo));
        }

        return personas.Count == 2 && personas.Select(p => p.Correo.ToLowerInvariant()).Distinct().Count() == 2
            ? Resultado.Exito<IReadOnlyList<SuperadministradorInicial>>(personas)
            : Invalida();
    }

    private static Resultado<IReadOnlyList<SuperadministradorInicial>> Invalida()
        => Resultado.Fallo<IReadOnlyList<SuperadministradorInicial>>(ErrorDeDominio.Validacion(
            "configuracion_invalida", "Plataforma:SuperadministradoresIniciales debe tener exactamente dos correos distintos y válidos."));

    [GeneratedRegex(@"^(?<nombres>[^<>]*)<(?<correo>[^<>]+)>$")]
    private static partial Regex ConNombre();

    [GeneratedRegex(@"^[^@\s<>]+@[^@\s<>]+\.[A-Za-z]{2,}$")]
    private static partial Regex CorreoValido();
}
