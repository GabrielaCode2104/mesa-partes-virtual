namespace MesaPartes.Api.IntegrationTests.Soporte;

/// <summary>
/// Reloj controlable para las pruebas de integración (vigencias de códigos, sesiones, invitaciones).
/// Hereda de <see cref="TimeProvider"/>; cuando T028 defina <c>IReloj</c> se adapta a ese puerto.
/// </summary>
public sealed class RelojSimulado : TimeProvider
{
    private DateTimeOffset _ahora;

    public RelojSimulado(DateTimeOffset? inicio = null)
    {
        _ahora = inicio ?? new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    }

    public override DateTimeOffset GetUtcNow() => _ahora;

    /// <summary>Adelanta el reloj la duración indicada.</summary>
    public void Avanzar(TimeSpan duracion) => _ahora = _ahora.Add(duracion);

    /// <summary>Fija el reloj en un instante concreto.</summary>
    public void Fijar(DateTimeOffset instante) => _ahora = instante;
}
