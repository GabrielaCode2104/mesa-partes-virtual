using MesaPartes.Domain.Compartido;

namespace MesaPartes.Api.IntegrationTests.Soporte;

/// <summary>
/// Reloj controlable para las pruebas de integración (vigencias de códigos, sesiones, invitaciones).
/// Hereda de <see cref="TimeProvider"/> e implementa el puerto <see cref="IReloj"/> del dominio (T028).
/// </summary>
public sealed class RelojSimulado : TimeProvider, IReloj
{
    private DateTimeOffset _ahora;

    public RelojSimulado(DateTimeOffset? inicio = null)
    {
        _ahora = inicio ?? new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    }

    public DateTimeOffset AhoraUtc => _ahora;

    public override DateTimeOffset GetUtcNow() => _ahora;

    /// <summary>Adelanta el reloj la duración indicada.</summary>
    public void Avanzar(TimeSpan duracion) => _ahora = _ahora.Add(duracion);

    /// <summary>Fija el reloj en un instante concreto.</summary>
    public void Fijar(DateTimeOffset instante) => _ahora = instante;
}
