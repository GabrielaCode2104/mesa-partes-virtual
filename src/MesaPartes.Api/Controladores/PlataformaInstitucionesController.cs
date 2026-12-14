using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Administracion;
using MesaPartes.Application.Instituciones;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Gestión de instituciones por el superadministrador (T082, FR-001 a FR-006). Solo con sesión activa de superadministrador en el
/// acceso de plataforma (<c>admin</c>): una sesión pendiente de segundo factor, de personal o de otra institución no pasa. Ninguna
/// ruta ni parámetro de consulta lleva datos personales: la búsqueda va en el cuerpo (RNF-12, FR-035).
/// </summary>
[ApiController]
[Route("plataforma")]
[Authorize(Policy = Politicas.SesionActiva)]
[Authorize(Roles = Roles.Superadministrador)]
public sealed partial class PlataformaInstitucionesController(IInstituciones instituciones, ILogger<PlataformaInstitucionesController> registro)
    : ControllerBase
{
    /// <summary>Tope del cuerpo de la subida del logotipo: 1 MB del archivo más el encuadre multipart (el límite exacto lo aplica el dominio).</summary>
    private const long LimiteDeLaSubida = 3L * 1024 * 1024;

    [HttpGet("instituciones")]
    public async Task<IActionResult> Listar(CancellationToken cancelacion)
        => Ok(await instituciones.ListarAsync(cancelacion));

    [HttpPost("instituciones")]
    public async Task<IActionResult> Registrar([FromBody] RegistrarInstitucionSolicitud solicitud, CancellationToken cancelacion)
    {
        var resultado = await instituciones.RegistrarAsync(
            new RegistroDeInstitucion(
                solicitud.Nombre, solicitud.Tipo, solicitud.Subdominio, solicitud.ColorInstitucional,
                new NuevoAdministrador(solicitud.PrimerAdministrador.Nombres, solicitud.PrimerAdministrador.Correo)),
            Actor,
            cancelacion);
        return resultado.EsFallo
            ? RespuestasDeError.De(resultado.Error!)
            : Created($"/plataforma/instituciones/{resultado.Valor.Id}", resultado.Valor);
    }

    [HttpPost("instituciones/buscar")]
    public async Task<IActionResult> Buscar([FromBody] BuscarInstitucionesSolicitud solicitud, CancellationToken cancelacion)
    {
        var resultado = await instituciones.BuscarAsync(solicitud.Termino, solicitud.Pagina, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(resultado.Valor);
    }

    [HttpGet("subdominios/disponibilidad")]
    public async Task<IActionResult> Disponibilidad([FromQuery] string? valor, CancellationToken cancelacion)
    {
        var resultado = await instituciones.ComprobarSubdominioAsync(valor, cancelacion);
        return Ok(new { disponible = resultado.Disponible, motivo = resultado.Motivo });
    }

    [HttpGet("instituciones/{institucionId:guid}")]
    public async Task<IActionResult> Obtener(Guid institucionId, CancellationToken cancelacion)
    {
        var resultado = await instituciones.ObtenerAsync(institucionId, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(resultado.Valor);
    }

    [HttpPut("instituciones/{institucionId:guid}")]
    public async Task<IActionResult> Editar(
        Guid institucionId, [FromBody] EditarInstitucionSolicitud solicitud, CancellationToken cancelacion)
    {
        var resultado = await instituciones.EditarAsync(
            institucionId, new EdicionDeInstitucion(solicitud.Nombre, solicitud.Tipo, solicitud.ColorInstitucional), Actor, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(resultado.Valor);
    }

    [HttpPut("instituciones/{institucionId:guid}/logotipo")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(LimiteDeLaSubida)]
    public async Task<IActionResult> ReemplazarLogotipo(Guid institucionId, IFormFile archivo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(archivo);

        // El tamaño se decide antes de leer el archivo; el formato, por su firma de bytes (nunca por el nombre ni el Content-Type).
        if (archivo.Length > Logotipo.TamanoMaximo)
        {
            AvisarLogotipoRechazado(Logotipo.CodigoDemasiadoGrande, null, null, archivo.Length);
            return RespuestasDeError.De(ErrorDeDominio.ContenidoDemasiadoGrande(Logotipo.CodigoDemasiadoGrande, Logotipo.MensajeDemasiadoGrande));
        }

        await using var flujo = archivo.OpenReadStream();
        using var memoria = new MemoryStream((int)archivo.Length);
        await flujo.CopyToAsync(memoria, cancelacion);
        var resultado = await instituciones.ReemplazarLogotipoAsync(institucionId, memoria.ToArray(), Actor, cancelacion);
        if (resultado.EsFallo && resultado.Error!.Codigo.StartsWith("logotipo_", StringComparison.Ordinal))
        {
            // Solo la regla, las dimensiones y el tamaño: nunca el contenido ni el nombre del archivo (R-230).
            var extensiones = resultado.Error.Extensiones;
            AvisarLogotipoRechazado(resultado.Error.Codigo, Medida(extensiones, "ancho"), Medida(extensiones, "alto"), memoria.Length);
        }

        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(resultado.Valor);
    }

    private static int? Medida(IReadOnlyDictionary<string, object>? extensiones, string nombre)
        => extensiones is not null && extensiones.TryGetValue(nombre, out var valor) && valor is int entero ? entero : null;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Logotipo rechazado por la regla {Regla} (ancho {Ancho}, alto {Alto}, tamaño {Tamano} bytes).")]
    private partial void AvisarLogotipoRechazado(string regla, int? ancho, int? alto, long tamano);

    [HttpPost("instituciones/{institucionId:guid}/administrador/reenviar-invitacion")]
    public async Task<IActionResult> ReenviarInvitacionDelAdministrador(
        Guid institucionId, [FromBody] ReenviarInvitacionAdministradorSolicitud solicitud, CancellationToken cancelacion)
    {
        var resultado = await instituciones.ReenviarInvitacionDelAdministradorAsync(
            institucionId, new NuevoAdministrador(solicitud.Nombres, solicitud.Correo), Actor, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : NoContent();
    }

    /// <summary>
    /// Restablece el segundo factor del administrador de la institución (FR-040): exige la referencia de la solicitud formal, no
    /// entrega ningún dato de la institución y queda en la auditoría de la institución.
    /// </summary>
    [HttpPost("instituciones/{institucionId:guid}/administrador/restablecer-segundo-factor")]
    public async Task<IActionResult> RestablecerSegundoFactorDelAdministrador(
        Guid institucionId,
        [FromBody] RestablecerSegundoFactorSolicitud solicitud,
        [FromServices] IRestablecimientosDeSegundoFactor restablecimientos,
        CancellationToken cancelacion)
    {
        var resultado = await restablecimientos.RestablecerDeAdministradorAsync(
            Actor.UsuarioId, institucionId, solicitud.ReferenciaSolicitud, Actor.DireccionIp, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : NoContent();
    }

    [HttpPost("instituciones/{institucionId:guid}/desactivar")]
    public async Task<IActionResult> Desactivar(Guid institucionId, CancellationToken cancelacion)
    {
        var resultado = await instituciones.DesactivarAsync(institucionId, Actor, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : NoContent();
    }

    [HttpPost("instituciones/{institucionId:guid}/reactivar")]
    public async Task<IActionResult> Reactivar(Guid institucionId, CancellationToken cancelacion)
    {
        var resultado = await instituciones.ReactivarAsync(institucionId, Actor, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : NoContent();
    }

    private ActorDePlataforma Actor => new(
        Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!),
        HttpContext.Connection.RemoteIpAddress?.ToString());
}
