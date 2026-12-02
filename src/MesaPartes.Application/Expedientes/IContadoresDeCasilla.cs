// En Expedientes y no en «Casilla»: un namespace MesaPartes.Application.Casilla tapaba la entidad Domain.Identidad.Casilla.
namespace MesaPartes.Application.Expedientes;

/// <summary>Contadores de la casilla (esquema <c>Casilla.contadores</c> del módulo 1).</summary>
public sealed record ContadoresDeCasilla(int Notificaciones, int Solicitudes, int Documentos)
{
    public static readonly ContadoresDeCasilla Vacios = new(0, 0, 0);
}

/// <summary>
/// Cuenta lo que hay en la casilla del titular dentro de la institución activa (T254, FR-016, FR-212, R-212): sus solicitudes
/// (expedientes presentados) y sus documentos (constancias depositadas). Las notificaciones son cero hasta que el corte 5 deposite
/// respuestas. No usa tipos del módulo 2: la consulta la resuelve Infrastructure.
/// </summary>
public interface IContadoresDeCasilla
{
    Task<ContadoresDeCasilla> DelTitularAsync(Guid usuarioId, CancellationToken cancelacion);
}
