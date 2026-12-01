using MesaPartes.Domain.Compartido;

namespace MesaPartes.Api.IntegrationTests.Soporte;

/// <summary>
/// Reloj controlable para las pruebas de integración (vigencias de códigos, sesiones, invitaciones).
/// Hereda de <see cref="TimeProvider"/> e implementa el puerto <see cref="IReloj"/> del dominio (T028).
/// </summary>
public sealed class RelojSimulado : TimeProvider, IReloj
{
    /// <summary>
    /// Instante en que arranca el reloj si la prueba no da otro. Ninguna prueba arranca su reloj antes de este día:
    /// los datos que la base siembra con la hora real (por ejemplo, la vigencia de los textos legales) se alinean a él
    /// en <c>EsquemaInicial</c>, para que el resultado no dependa de la fecha en que se ejecuta la suite.
    /// </summary>
    public static readonly DateTimeOffset InicioPorDefecto = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private DateTimeOffset _ahora;

    public RelojSimulado(DateTimeOffset? inicio = null)
    {
        _ahora = inicio ?? InicioPorDefecto;
    }

    public DateTimeOffset AhoraUtc => _ahora;

    public override DateTimeOffset GetUtcNow() => _ahora;

    /// <summary>Adelanta el reloj la duración indicada.</summary>
    public void Avanzar(TimeSpan duracion) => _ahora = _ahora.Add(duracion);

    /// <summary>Fija el reloj en un instante concreto.</summary>
    public void Fijar(DateTimeOffset instante) => _ahora = instante;
}
