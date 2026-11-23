using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;

namespace MesaPartes.Infrastructure;

/// <summary>Reloj de producción: la hora UTC del sistema (T066). Las pruebas usan un reloj simulado.</summary>
public sealed class RelojDelSistema(TimeProvider proveedor) : IReloj
{
    public RelojDelSistema()
        : this(TimeProvider.System)
    {
    }

    public DateTimeOffset AhoraUtc => proveedor.GetUtcNow();
}

/// <summary>
/// Publicador que se usa cuando no hay servidor de trabajos configurado (<c>ConnectionStrings:Hangfire</c>): publicar
/// falla con un mensaje claro en lugar de perder el mensaje en silencio. El mensaje queda <c>pendiente</c> y el barrido lo
/// recupera cuando haya servidor.
/// </summary>
public sealed class PublicadorDeEnviosInactivo : IPublicadorDeEnvios
{
    public void Publicar(Guid mensajeId, Guid? institucionId)
        => throw new InvalidOperationException(
            "No hay servidor de trabajos en segundo plano configurado (ConnectionStrings:Hangfire); el mensaje queda pendiente.");
}
