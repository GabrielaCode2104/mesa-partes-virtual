using MesaPartes.Domain.Compartido;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.ValueGeneration;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>
/// Generador de claves primarias UUID v7 para EF Core. Usa la hora del <see cref="IReloj"/> del contexto, no la del
/// sistema, para que las pruebas con reloj simulado sean deterministas. Genera valores definitivos (no temporales).
/// </summary>
public sealed class GeneradorUuidV7 : ValueGenerator<Guid>
{
    public override bool GeneratesTemporaryValues => false;

    public override Guid Next(EntityEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (entry.Context is not MesaPartesDbContext contexto)
        {
            throw new InvalidOperationException(
                $"{nameof(GeneradorUuidV7)} solo se usa con un {nameof(MesaPartesDbContext)}.");
        }

        return Identificadores.Nuevo(contexto.Reloj);
    }
}
