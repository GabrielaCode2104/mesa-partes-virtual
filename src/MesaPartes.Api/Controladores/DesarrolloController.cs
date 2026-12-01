using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Endpoints de apoyo solo para <c>Development</c> (T053, R-08): permiten leer los mensajes que dejaron los adaptadores
/// falsos de correo y SMS (por ejemplo, un código de verificación) sin proveedor. En cualquier otro entorno responden
/// 404 como si no existieran; nunca se documentan en el contrato.
/// </summary>
[ApiController]
[Route("dev")]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class DesarrolloController(
    IHostEnvironment entorno, IBuzonDeDesarrollo buzon, ILectorDeLogotiposDeDesarrollo? logotipos = null) : ControllerBase
{
    /// <summary>
    /// <c>GET /dev/logotipos/{clave}</c>: el logotipo guardado en el almacén falso (P060). El Worker lo reenvía desde
    /// <c>/api/dev/logotipos/{clave}</c>, así la imagen sale del mismo origen que la interfaz, como en producción. Solo sirve claves
    /// de logotipo (nunca una ruta arbitraria) y responde 404 si no existe o fuera de <c>Development</c>.
    /// </summary>
    [HttpGet("logotipos/{**clave}")]
    public IActionResult ObtenerLogotipo(string clave)
    {
        if (!entorno.IsDevelopment() || logotipos?.Leer(clave) is not { } logotipo)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = logotipo.ControlDeCache;
        return File(logotipo.Contenido, logotipo.TipoDeContenido);
    }

    /// <summary><c>GET /dev/mensajes</c>: los mensajes capturados, del más reciente al más antiguo.</summary>
    [HttpGet("mensajes")]
    public ActionResult<IReadOnlyList<MensajeCapturado>> ObtenerMensajes()
    {
        if (!entorno.IsDevelopment())
        {
            return NotFound();
        }

        return Ok(buzon.Mensajes.OrderByDescending(m => m.RecibidoEn).ToList());
    }
}
