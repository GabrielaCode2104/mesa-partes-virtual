using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Persistencia.Entidades;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>
/// Registro de auditoría sobre el <see cref="MesaPartesDbContext"/> de la solicitud (T049, FR-036). Agrega el evento a la
/// unidad de trabajo sin guardarla: queda en la misma transacción que el cambio auditado. La institución sale del contexto
/// (nula en el ámbito de plataforma), la fecha del reloj y la huella de origen del HMAC de la IP, que nunca se guarda.
/// </summary>
public sealed class RegistroDeAuditoria(
    MesaPartesDbContext db, IContextoDeInstitucion contexto, IReloj reloj, HuellaDeOrigen huella) : IRegistroDeAuditoria
{
    public void Registrar(SolicitudDeAuditoria solicitud)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        db.Add(new EventoDeAuditoria
        {
            InstitucionId = contexto.EsPlataforma ? null : contexto.InstitucionId,
            OcurrioEn = reloj.AhoraUtc,
            ActorUsuarioId = solicitud.ActorUsuarioId,
            ActorRol = solicitud.ActorRol,
            Accion = solicitud.Accion,
            EntidadTipo = solicitud.EntidadTipo,
            EntidadId = solicitud.EntidadId,
            Resultado = solicitud.Resultado,
            Motivo = solicitud.Motivo,
            HuellaOrigen = string.IsNullOrWhiteSpace(solicitud.DireccionIp) ? null : huella.Calcular(solicitud.DireccionIp),
            CorrelacionId = solicitud.CorrelacionId,
        });
    }
}
