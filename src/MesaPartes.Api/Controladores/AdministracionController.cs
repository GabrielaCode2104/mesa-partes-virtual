using System.Security.Claims;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Administracion;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Controladores;

/// <summary>
/// Configuración de la institución por su administrador (T125, FR-030, FR-031): horario de atención y días inhábiles. Solo con sesión
/// activa de administrador de la institución; todo lo que toca es de la institución de la sesión. Las áreas llegan con T123 y T125.
/// </summary>
[ApiController]
[Route("admin")]
[Authorize(Policy = Politicas.SesionActiva)]
[Authorize(Roles = Roles.AdministradorDeInstitucion)]
public sealed class AdministracionController(IHorarioDeAtencion horario, IDiasInhabiles diasInhabiles) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private string? Ip => HttpContext.Connection.RemoteIpAddress?.ToString();

    [HttpGet("horario")]
    public async Task<IActionResult> ObtenerHorario(CancellationToken cancelacion)
        => Ok(Contrato(await horario.ObtenerAsync(cancelacion)));

    [HttpPut("horario")]
    public async Task<IActionResult> ActualizarHorario([FromBody] HorarioContrato? solicitud, CancellationToken cancelacion)
    {
        var tramos = new List<TramoDeAtencion>();
        foreach (var tramo in solicitud?.Tramos ?? [])
        {
            var leido = ReglasDeHorario.LeerTramo(tramo.DiaSemana, tramo.HoraApertura, tramo.HoraCierre);
            if (leido.EsFallo)
            {
                return RespuestasDeError.De(leido.Error!);
            }

            tramos.Add(leido.Valor);
        }

        var resultado = await horario.ReemplazarAsync(Actor, tramos, Ip, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(Contrato(resultado.Valor));
    }

    [HttpGet("dias-inhabiles")]
    public async Task<IActionResult> ListarDiasInhabiles([FromQuery] DateOnly? desde, CancellationToken cancelacion)
        => Ok((await diasInhabiles.ListarAsync(desde, cancelacion)).Select(Contrato));

    [HttpPost("dias-inhabiles")]
    public async Task<IActionResult> CrearDiaInhabil([FromBody] DiaInhabilSolicitud? solicitud, CancellationToken cancelacion)
    {
        if (solicitud?.Fecha is not { } fecha)
        {
            return RespuestasDeError.De(FechaObligatoria);
        }

        var resultado = await diasInhabiles.CrearAsync(Actor, fecha, solicitud.Motivo, Ip, cancelacion);
        return resultado.EsFallo
            ? RespuestasDeError.De(resultado.Error!)
            : Created($"/admin/dias-inhabiles/{resultado.Valor.Id}", Contrato(resultado.Valor));
    }

    [HttpPut("dias-inhabiles/{diaId:guid}")]
    public async Task<IActionResult> EditarDiaInhabil(Guid diaId, [FromBody] DiaInhabilSolicitud? solicitud, CancellationToken cancelacion)
    {
        if (solicitud?.Fecha is not { } fecha)
        {
            return RespuestasDeError.De(FechaObligatoria);
        }

        var resultado = await diasInhabiles.EditarAsync(Actor, diaId, fecha, solicitud.Motivo, Ip, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : Ok(Contrato(resultado.Valor));
    }

    [HttpDelete("dias-inhabiles/{diaId:guid}")]
    public async Task<IActionResult> EliminarDiaInhabil(Guid diaId, CancellationToken cancelacion)
    {
        var resultado = await diasInhabiles.EliminarAsync(Actor, diaId, Ip, cancelacion);
        return resultado.EsFallo ? RespuestasDeError.De(resultado.Error!) : NoContent();
    }

    private static readonly ErrorDeDominio FechaObligatoria = ErrorDeDominio.Validacion("validacion", "Indique la fecha del día inhábil.");

    private static HorarioContrato Contrato(IReadOnlyList<TramoDeAtencion> tramos)
        => new([.. tramos.Select(t => new TramoDeHorarioContrato(t.DiaSemana, ReglasDeHorario.Formatear(t.Apertura), ReglasDeHorario.Formatear(t.Cierre)))]);

    private static DiaInhabilRespuesta Contrato(DiaInhabilVista dia) => new(dia.Id, dia.Fecha, dia.Motivo);
}
