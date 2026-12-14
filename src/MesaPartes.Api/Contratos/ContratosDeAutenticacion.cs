using System.ComponentModel.DataAnnotations;
using MesaPartes.Domain.Compartido;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Contratos;

/// <summary>Cuerpo de <c>POST /auth/iniciar-sesion</c>.</summary>
public sealed record IniciarSesionSolicitud(
    [Required, RegularExpression("^[0-9]{8}$")] string Dni,
    [Required, StringLength(128, MinimumLength = 1)] string Contrasena);

/// <summary>Cuerpo de los endpoints que reciben el código de 6 dígitos de la aplicación autenticadora.</summary>
public sealed record CodigoSolicitud([Required, RegularExpression("^[0-9]{6}$")] string Codigo);

/// <summary>Cuerpo de <c>POST /auth/segundo-factor/recuperacion</c>.</summary>
public sealed record CodigoDeRecuperacionSolicitud([Required, StringLength(32, MinimumLength = 8)] string CodigoRecuperacion);

/// <summary>Cuerpo de <c>POST /auth/contrasena/olvide</c>.</summary>
public sealed record OlvideContrasenaSolicitud([Required, StringLength(254, MinimumLength = 3)] string Correo);

/// <summary>Cuerpo de <c>POST /auth/contrasena/restablecer</c>.</summary>
public sealed record RestablecerContrasenaSolicitud(
    [Required, StringLength(512, MinimumLength = 1)] string Token,
    [Required, StringLength(1024, MinimumLength = 1)] string ContrasenaNueva);

/// <summary>Cuerpo de <c>PUT /cuenta/contrasena</c>.</summary>
public sealed record CambiarContrasenaSolicitud(
    [Required, StringLength(1024, MinimumLength = 1)] string ContrasenaActual,
    [Required, StringLength(1024, MinimumLength = 1)] string ContrasenaNueva,
    [RegularExpression("^[0-9]{6}$")] string? CodigoSegundoFactor);

/// <summary>Cuerpo de los restablecimientos del segundo factor; las reglas de la referencia las aplica el dominio (422).</summary>
public sealed record RestablecerSegundoFactorSolicitud(string? ReferenciaSolicitud);

/// <summary>Cuerpo de <c>DELETE /cuenta/segundo-factor</c>.</summary>
public sealed record DesactivarSegundoFactorSolicitud(
    [Required, StringLength(1024, MinimumLength = 1)] string ContrasenaActual,
    [Required, RegularExpression("^[0-9]{6}$")] string Codigo);

/// <summary>Esquema <c>Cuenta</c> de <c>openapi.yaml</c>; sin celular de contacto, <c>CelularEnmascarado</c> es nulo (enmienda 30).</summary>
public sealed record CuentaRespuesta(
    string DniEnmascarado,
    string Nombres,
    string CorreoEnmascarado,
    string? CelularEnmascarado,
    bool CorreoVerificado,
    bool CelularVerificado,
    DateTimeOffset? ContrasenaCambiadaEn,
    bool SegundoFactorActivo,
    bool SegundoFactorObligatorio,
    IReadOnlyList<string> Roles,
    string? AreaNombre,
    bool TieneCasilla);

/// <summary>Esquema <c>SesionActual</c> de <c>openapi.yaml</c>.</summary>
public sealed record SesionActualRespuesta(
    string Estado, IReadOnlyList<string> Roles, string? Nombres, DateTimeOffset? ExpiraPorInactividadEn);

/// <summary>Respuesta de <c>POST /cuenta/segundo-factor/confirmar</c>: los códigos se muestran una sola vez.</summary>
public sealed record CodigosDeRecuperacionRespuesta(IReadOnlyList<string> CodigosRecuperacion);

/// <summary>Cuerpo de <c>POST /invitaciones/consultar</c>.</summary>
public sealed record TokenSolicitud([Required, StringLength(512, MinimumLength = 1)] string Token);

/// <summary>
/// Cuerpo de <c>POST /invitaciones/codigos</c> (esquema <c>SolicitarCodigosDeInvitacion</c>): el token y el DNI (enmienda 30, sin
/// celular). Una propiedad no prevista, como el antiguo <c>celular</c>, responde <c>422 validacion</c> en lugar de ignorarse.
/// </summary>
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record SolicitarCodigosSolicitud(
    [Required, StringLength(512, MinimumLength = 1)] string Token,
    [Required, RegularExpression("^[0-9]{8}$")] string Dni);

/// <summary>
/// Cuerpo de <c>POST /invitaciones/activar</c> (esquema <c>ActivarInvitacion</c>) para una persona sin cuenta: sin celular ni código
/// del celular (enmienda 30); si llegan, responde <c>422 validacion</c>.
/// </summary>
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record ActivarInvitacionSolicitud(
    [Required, StringLength(512, MinimumLength = 1)] string Token,
    [RegularExpression("^[0-9]{8}$")] string? Dni,
    [StringLength(128)] string? Contrasena,
    [RegularExpression("^[0-9]{6}$")] string? CodigoCorreo);

/// <summary>
/// Esquema <c>Invitacion</c> del contrato. <c>institucion</c> es obligatorio y anulable: en el acceso de plataforma se escribe en
/// <c>null</c> aunque la API omita los demás campos ausentes (T398, enmienda 19).
/// </summary>
public sealed record InvitacionRespuesta(
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.Never)]
    MesaPartes.Application.Administracion.IdentidadPublicaDeInstitucion? Institucion,
    string Rol,
    string Nombres,
    string CorreoEnmascarado,
    bool RequiereDatosPersonales,
    bool RequiereSesion);

/// <summary>Traduce un error de dominio a una respuesta RFC 9457 con el campo <c>codigo</c> (RNF-12).</summary>
public static class RespuestasDeError
{
    public static ObjectResult De(ErrorDeDominio error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var estado = error.Tipo switch
        {
            TipoDeError.NoAutenticado => StatusCodes.Status401Unauthorized,
            TipoDeError.Prohibido => StatusCodes.Status403Forbidden,
            TipoDeError.NoEncontrado => StatusCodes.Status404NotFound,
            TipoDeError.Conflicto => StatusCodes.Status409Conflict,
            TipoDeError.DemasiadasSolicitudes => StatusCodes.Status429TooManyRequests,
            TipoDeError.Bloqueado => StatusCodes.Status423Locked,
            TipoDeError.ContenidoDemasiadoGrande => StatusCodes.Status413PayloadTooLarge,
            TipoDeError.TipoDeContenidoNoSoportado => StatusCodes.Status415UnsupportedMediaType,
            TipoDeError.ServicioNoDisponible => StatusCodes.Status503ServiceUnavailable, // P120
            _ => StatusCodes.Status422UnprocessableEntity,
        };
        var cuerpo = new Dictionary<string, object>
        {
            ["type"] = "about:blank",
            ["title"] = error.Mensaje,
            ["status"] = estado,
            ["codigo"] = error.Codigo,
        };
        if (error.Extensiones is not null)
        {
            foreach (var (nombre, valor) in error.Extensiones)
            {
                cuerpo[nombre] = valor;
            }
        }

        var resultado = new ObjectResult(cuerpo) { StatusCode = estado };
        resultado.ContentTypes.Add("application/problem+json");
        return resultado;
    }
}
