namespace MesaPartes.Domain.Compartido;

/// <summary>
/// Fuente única de la hora actual. El dominio y la aplicación nunca leen <c>DateTime.UtcNow</c> directamente:
/// piden la hora a este puerto para que las vigencias (códigos, sesiones, invitaciones) se puedan probar con un
/// reloj simulado.
/// </summary>
public interface IReloj
{
    /// <summary>Instante actual en UTC.</summary>
    DateTimeOffset AhoraUtc { get; }
}
