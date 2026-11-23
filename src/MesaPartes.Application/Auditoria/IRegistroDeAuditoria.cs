namespace MesaPartes.Application.Auditoria;

/// <summary>
/// Puerto del registro de auditoría (FR-036, R-12). El evento queda en la unidad de trabajo de la solicitud: se confirma
/// o se descarta junto con el cambio auditado, en la misma transacción. La institución del evento es la del contexto de la
/// solicitud (nula en el ámbito de plataforma) y la fecha sale del reloj; el llamador no puede elegirlas.
/// </summary>
public interface IRegistroDeAuditoria
{
    /// <summary>Agrega el evento a la unidad de trabajo actual; se guarda con el siguiente <c>SaveChanges</c>.</summary>
    void Registrar(SolicitudDeAuditoria solicitud);
}
