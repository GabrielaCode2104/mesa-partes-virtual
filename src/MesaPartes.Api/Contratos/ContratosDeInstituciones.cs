using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace MesaPartes.Api.Contratos;

/// <summary>
/// Esquema <c>InstitucionPublica</c> de <c>GET /institucion/actual</c> (FR-004): la identidad y, desde P081, el horario de atención
/// (información pública, sin datos personales), con los tramos ordenados por día y apertura. <c>AvisosPorSms</c> (T379, FR-287) dice si
/// el canal SMS está encendido (<c>Mensajeria:CanalSms</c>, enmienda 30, apagado por defecto); los textos para el administrado mencionan
/// el SMS solo si es verdadero.
/// </summary>
public sealed record InstitucionPublicaRespuesta(
    string Nombre, string Tipo, string Subdominio, string? LogotipoUrl, string ColorInstitucional, bool AvisosPorSms,
    IReadOnlyList<TramoDeHorarioContrato> Horario);

/// <summary>
/// Primer administrador del esquema <c>RegistrarInstitucion</c>: solo nombres y correo (FR-001). Una propiedad no prevista, como
/// <c>dni</c> o <c>celular</c>, responde <c>422 validacion</c> en lugar de ignorarse (T481, enmienda 31).
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PrimerAdministradorSolicitud(
    [Required, StringLength(150)] string Nombres,
    [Required, StringLength(254)] string Correo);

/// <summary>Cuerpo de <c>POST /plataforma/instituciones</c> (esquema <c>RegistrarInstitucion</c>, sin propiedades ajenas).</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RegistrarInstitucionSolicitud(
    [Required, StringLength(150)] string Nombre,
    [Required, StringLength(10)] string Tipo,
    [Required, StringLength(60)] string Subdominio,
    [Required, StringLength(20)] string ColorInstitucional,
    [Required] PrimerAdministradorSolicitud PrimerAdministrador);

/// <summary>
/// Cuerpo de <c>POST /plataforma/instituciones/{institucionId}/administrador/reenviar-invitacion</c> (T143): solo nombres y correo.
/// Una propiedad no prevista, como <c>dni</c> o <c>celular</c>, responde <c>422 validacion</c> (T481, enmienda 31).
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReenviarInvitacionAdministradorSolicitud(
    [Required, StringLength(150)] string Nombres,
    [Required, StringLength(254)] string Correo);

/// <summary>Cuerpo de <c>PUT /plataforma/instituciones/{institucionId}</c> (esquema <c>EditarInstitucion</c>).</summary>
public sealed record EditarInstitucionSolicitud(
    [StringLength(150)] string? Nombre,
    [StringLength(10)] string? Tipo,
    [StringLength(20)] string? ColorInstitucional);

/// <summary>Cuerpo de <c>POST /plataforma/instituciones/buscar</c> (esquema <c>BuscarInstituciones</c>, sin propiedades ajenas).</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BuscarInstitucionesSolicitud(
    [Required, StringLength(100, MinimumLength = 2)] string Termino,
    [Range(1, int.MaxValue)] int Pagina = 1);
