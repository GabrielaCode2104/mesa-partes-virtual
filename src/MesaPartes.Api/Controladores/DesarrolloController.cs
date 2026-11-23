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
public sealed class DesarrolloController(IHostEnvironment entorno, IBuzonDeDesarrollo buzon) : ControllerBase
{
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
