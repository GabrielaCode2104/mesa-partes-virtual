using MesaPartes.Infrastructure.Cifrado;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Cifra los datos personales de <see cref="Usuario"/> al guardar y los descifra al leer. Se usa un interceptor y
/// no un convertidor de valor porque el cifrado necesita el identificador de la fila (datos asociados completos),
/// que un convertidor de EF Core no conoce. Mecanismo que T043 generaliza. Provisional de T026.
/// Debe registrarse como <b>singleton</b>: EF Core crea un proveedor de servicios interno por cada instancia de
/// interceptor distinta, y uno con ámbito de solicitud agota el límite de proveedores. El estado de la solicitud
/// (institución y claves) se toma del <see cref="IdentidadDbContext"/> en uso.
/// </summary>
public sealed class InterceptorDeCifradoDeUsuarios : SaveChangesInterceptor, IMaterializationInterceptor
{
    private const string Tabla = "usuarios";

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

    public object InitializedInstance(MaterializationInterceptionData materializationData, object entity)
    {
        if (entity is Usuario usuario && materializationData.Context is IdentidadDbContext contexto)
        {
            var protector = contexto.Protector;
            usuario.Dni = Descifrar(protector, usuario.DniCifrado, "dni", usuario.Id);
            usuario.Correo = Descifrar(protector, usuario.CorreoCifrado, "correo", usuario.Id);
            usuario.Celular = Descifrar(protector, usuario.CelularCifrado, "celular", usuario.Id);
            usuario.Nombres = Descifrar(protector, usuario.NombresCifrado, "nombres", usuario.Id);
        }

        return entity;
    }

    private static void CifrarPendientes(DbContext? contexto)
    {
        if (contexto is not IdentidadDbContext identidad)
        {
            return;
        }

        var protector = identidad.Protector;
        foreach (var entrada in identidad.ChangeTracker.Entries<Usuario>()
                     .Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            var usuario = entrada.Entity;
            var esNuevo = entrada.State == EntityState.Added;
            usuario.DniCifrado = Cifrar(protector, usuario.Dni, usuario.DniCifrado, esNuevo, "dni", usuario.Id);
            usuario.CorreoCifrado = Cifrar(protector, usuario.Correo, usuario.CorreoCifrado, esNuevo, "correo", usuario.Id);
            usuario.CelularCifrado = Cifrar(protector, usuario.Celular, usuario.CelularCifrado, esNuevo, "celular", usuario.Id);
            usuario.NombresCifrado = Cifrar(protector, usuario.Nombres, usuario.NombresCifrado, esNuevo, "nombres", usuario.Id);
        }
    }

    // En una fila ya guardada solo se vuelve a cifrar si todavía no tiene valor cifrado (limitación de la prueba
    // de concepto: T043 detectará los cambios con el seguimiento de EF Core).
    private static byte[]? Cifrar(ProtectorDeDatos protector, string? texto, byte[]? actual, bool esNuevo, string columna, Guid fila)
        => texto is not null && (esNuevo || actual is null) ? protector.Cifrar(texto, Tabla, columna, fila) : actual;

    private static string? Descifrar(ProtectorDeDatos protector, byte[]? sobre, string columna, Guid fila)
        => sobre is null ? null : protector.Descifrar(sobre, Tabla, columna, fila);
}
