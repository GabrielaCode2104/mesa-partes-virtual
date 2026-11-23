using System.Runtime.CompilerServices;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MesaPartes.Infrastructure.Cifrado;

/// <summary>
/// Último texto en claro conocido de cada entidad leída o guardada (T043). Permite saber, al guardar, qué columnas
/// cambiaron de verdad y volver a cifrar solo esas: un valor sin cambios conserva su sobre cifrado (y su nonce), y uno
/// modificado se vuelve a cifrar siempre. La tabla es débil: no retiene entidades que el contexto ya soltó.
/// </summary>
internal static class SeguimientoDeTextoEnClaro
{
    private static readonly ConditionalWeakTable<object, Dictionary<string, string?>> Conocidos = new();

    public static string? Obtener(object entidad, string columna)
        => Conocidos.TryGetValue(entidad, out var valores) && valores.TryGetValue(columna, out var valor) ? valor : null;

    public static void Registrar(object entidad, string columna, string? valor)
        => Conocidos.GetOrCreateValue(entidad)[columna] = valor;
}

/// <summary>
/// Cifra con AES-256-GCM las columnas de datos personales al guardar y las descifra al materializar la entidad
/// (T043, R-05, FR-034). Se usan interceptores y no convertidores de valor porque el cifrado necesita el identificador
/// de la fila (datos asociados completos <c>institucion|tabla|columna|fila</c>), que un convertidor de EF Core no conoce.
/// </summary>
/// <remarks>
/// <b>Debe registrarse como singleton</b>: EF Core crea un proveedor de servicios interno por cada instancia de
/// interceptor distinta, y uno con ámbito de solicitud agota el límite de proveedores. Por eso no guarda estado de la
/// solicitud: el protector y la institución se toman del <see cref="MesaPartesDbContext"/> en uso. Si una entidad trae
/// texto en claro y el contexto no tiene protector, lanza excepción (falla cerrado); nunca guarda el texto en claro.
/// Los cambios se detectan comparando el texto en claro actual con el último conocido
/// (<see cref="SeguimientoDeTextoEnClaro"/>).
/// </remarks>
public sealed class InterceptorDeCifradoDeColumnas : SaveChangesInterceptor, IMaterializationInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        CifrarPendientes(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        CifrarPendientes(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        ActualizarSeguimiento(eventData.Context);
        return base.SavedChanges(eventData, result);
    }

    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        ActualizarSeguimiento(eventData.Context);
        return base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public object InitializedInstance(MaterializationInterceptionData materializationData, object entity)
    {
        var columnas = ColumnasCifradas.De(entity.GetType());
        if (columnas.Count == 0 || materializationData.Context is not MesaPartesDbContext { Protector: { } protector })
        {
            return entity;
        }

        foreach (var columna in columnas)
        {
            var sobre = columna.LeerCifrado(entity);
            string? claro = null;
            if (sobre is { Length: > 0 })
            {
                claro = protector.Descifrar(sobre, columna.Tabla, columna.Columna, columna.FilaDe(entity));
            }

            columna.EscribirEnClaro(entity, claro);
            SeguimientoDeTextoEnClaro.Registrar(entity, columna.Columna, claro);
        }

        return entity;
    }

    private static void CifrarPendientes(DbContext? contexto)
    {
        if (contexto is not MesaPartesDbContext db)
        {
            return;
        }

        foreach (var entrada in db.ChangeTracker.Entries()
                     .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Unchanged)
                     .ToList())
        {
            foreach (var columna in ColumnasCifradas.De(entrada.Entity.GetType()))
            {
                var claro = columna.LeerEnClaro(entrada.Entity);
                if (claro is null)
                {
                    continue; // sin texto en claro: se conserva el valor cifrado que ya trae la entidad
                }

                var esNuevo = entrada.State == EntityState.Added;
                if (!esNuevo && string.Equals(claro, SeguimientoDeTextoEnClaro.Obtener(entrada.Entity, columna.Columna), StringComparison.Ordinal))
                {
                    continue; // sin cambios: conserva su sobre cifrado
                }

                var protector = db.Protector
                    ?? throw new InvalidOperationException(
                        $"{entrada.Entity.GetType().Name}.{columna.Columna} trae texto en claro y el contexto no tiene protector de datos.");
                var fila = columna.FilaDe(entrada.Entity);
                if (fila == Guid.Empty)
                {
                    throw new InvalidOperationException(
                        $"{entrada.Entity.GetType().Name} no tiene identificador: es parte de los datos asociados del cifrado.");
                }

                // Se escribe con el seguimiento de EF Core para que la columna quede marcada como modificada aunque la
                // detección automática de cambios ya haya pasado.
                var propiedad = entrada.Property(columna.Cifrada.Name);
                propiedad.CurrentValue = protector.Cifrar(claro, columna.Tabla, columna.Columna, fila);
                if (!esNuevo)
                {
                    propiedad.IsModified = true;
                }
            }
        }
    }

    private static void ActualizarSeguimiento(DbContext? contexto)
    {
        if (contexto is not MesaPartesDbContext db)
        {
            return;
        }

        foreach (var entrada in db.ChangeTracker.Entries().Where(e => e.State != EntityState.Detached).ToList())
        {
            foreach (var columna in ColumnasCifradas.De(entrada.Entity.GetType()))
            {
                SeguimientoDeTextoEnClaro.Registrar(entrada.Entity, columna.Columna, columna.LeerEnClaro(entrada.Entity));
            }
        }
    }
}
