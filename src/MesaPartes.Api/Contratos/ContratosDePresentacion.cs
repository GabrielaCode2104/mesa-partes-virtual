using MesaPartes.Application.Expedientes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.Contratos;

/// <summary>Cuerpo de <c>POST /presentaciones/borradores/{id}/enviar</c>.</summary>
public sealed record EnviarBorradorSolicitud(bool? DeclaracionDeVeracidad);

/// <summary>
/// Esquema <c>ExpedienteDelAdministrado</c>: el resumen con el plazo y el avance, en un solo nivel, y la observación pendiente si la
/// hay (T290, FR-233).
/// </summary>
public sealed record ExpedienteDelAdministradoRespuesta(
    Guid Id, string Numero, string Tramite, string Estado, string? ParaBeneficiario, string Nota, DateTimeOffset ActualizadoEn, bool PagoEnCurso,
    DateTimeOffset PresentadoEn, DateTimeOffset? VenceEn, bool PlazoSuspendido, string Costo, bool DebePagar, IReadOnlyList<PasoDeAvance> Avance,
    ObservacionDelAdministradoVista? Observacion)
{
    public static ExpedienteDelAdministradoRespuesta De(ExpedienteDelAdministradoVista vista)
    {
        ArgumentNullException.ThrowIfNull(vista);
        var r = vista.Resumen;
        return new(r.Id, r.Numero, r.Tramite, r.Estado, r.ParaBeneficiario, r.Nota, r.ActualizadoEn, r.PagoEnCurso,
            vista.PresentadoEn, vista.VenceEn, vista.PlazoSuspendido, vista.Costo, vista.DebePagar, vista.Avance, vista.Observacion);
    }
}

/// <summary>Cuerpo de <c>POST /expedientes/{id}/subsanar</c>.</summary>
public sealed record SubsanarSolicitud(IReadOnlyList<Guid>? AdjuntoIds, string? Comentario);

/// <summary>Respuestas de la presentación que no vienen de un <c>ErrorDeDominio</c>.</summary>
public static class RespuestasDePresentacion
{
    public const string ClaveDeSolicitudRequerida = "clave_de_solicitud_requerida";

    /// <summary><c>400</c>: falta el encabezado <c>Idempotency-Key</c> o no es un UUID.</summary>
    public static ObjectResult SinClaveDeSolicitud()
    {
        var resultado = new ObjectResult(new Dictionary<string, object>
        {
            ["type"] = "about:blank",
            ["title"] = "Falta el encabezado Idempotency-Key con un identificador válido.",
            ["status"] = StatusCodes.Status400BadRequest,
            ["codigo"] = ClaveDeSolicitudRequerida,
        })
        { StatusCode = StatusCodes.Status400BadRequest };
        resultado.ContentTypes.Add("application/problem+json");
        return resultado;
    }
}
