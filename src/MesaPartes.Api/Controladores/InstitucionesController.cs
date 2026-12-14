using MesaPartes.Api.Contratos;
using MesaPartes.Application.Administracion;
using MesaPartes.Application.Instituciones;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Identidad pública de la institución del subdominio (T082, FR-004, FR-005). No requiere sesión. El subdominio inexistente
/// (<c>404 institucion_no_encontrada</c>) y la institución desactivada (<c>403 institucion_no_disponible</c>) los resuelve antes el
/// middleware de resolución de institución, sin llegar aquí.
/// </summary>
[ApiController]
[Route("institucion")]
[AllowAnonymous]
public sealed class InstitucionesController(
    IInstituciones instituciones, ICalendarioInstitucional calendario, OpcionesDeMensajeria mensajeria) : ControllerBase
{
    [HttpGet("actual")]
    public async Task<IActionResult> Actual(CancellationToken cancelacion)
    {
        var resultado = await instituciones.ObtenerIdentidadActualAsync(cancelacion);
        if (resultado.EsFallo)
        {
            return RespuestasDeError.De(resultado.Error!);
        }

        // P081: el horario es información pública; se lee del calendario en caché, que se invalida al cambiarlo.
        var identidad = resultado.Valor;
        var datos = await calendario.ObtenerAsync(cancelacion);
        var horario = datos.Horario.Tramos
            .OrderBy(t => t.DiaSemana).ThenBy(t => t.Apertura)
            .Select(t => new TramoDeHorarioContrato(t.DiaSemana, ReglasDeHorario.Formatear(t.Apertura), ReglasDeHorario.Formatear(t.Cierre)));
        // T379 (FR-287) y T470 (enmienda 30, R-232): hoy no hay ajuste por institución; los avisos por SMS existen solo con el canal
        // SMS encendido (Mensajeria:CanalSms, apagado por defecto).
        var avisosPorSms = mensajeria.SmsEncendido;
        return Ok(new InstitucionPublicaRespuesta(
            identidad.Nombre, identidad.Tipo, identidad.Subdominio, identidad.LogotipoUrl, identidad.ColorInstitucional, avisosPorSms, [.. horario]));
    }
}
