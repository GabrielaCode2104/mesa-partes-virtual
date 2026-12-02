using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Invitaciones;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>
/// Calcula al guardar los índices ciegos HMAC-SHA256 (clave por institución, R-05) a partir del texto en claro:
/// <c>usuarios.dni_idx</c> (nombre de usuario de Identity), <c>usuarios.correo_idx</c> e <c>invitaciones.correo_idx</c>.
/// Permite búsqueda exacta y unicidad por institución sin descifrar (T043, FR-034, FR-038).
/// </summary>
/// <remarks>
/// <b>Singleton</b> como el interceptor de cifrado: toma el calculador y, con él, la institución del
/// <see cref="MesaPartesDbContext"/> en uso. Solo recalcula un índice cuando la entidad es nueva o su texto en claro
/// cambió respecto del último conocido; sin calculador en el contexto y con texto en claro lanza excepción.
/// </remarks>
public sealed class InterceptorDeIndicesCiegos : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        CalcularPendientes(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        CalcularPendientes(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static void CalcularPendientes(DbContext? contexto)
    {
        if (contexto is not MesaPartesDbContext db)
        {
            return;
        }

        foreach (var entrada in db.ChangeTracker.Entries()
                     .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Unchanged)
                     .ToList())
        {
            switch (entrada.Entity)
            {
                case Usuario usuario:
                    Recalcular(db, entrada, "dni", usuario.Dni, nameof(Usuario.NormalizedUserName), (c, v) => c.DeDni(v));
                    Recalcular(db, entrada, "correo", usuario.Correo, nameof(Usuario.CorreoIdx), (c, v) => c.DeCorreo(v));
                    break;
                case Invitacion invitacion:
                    Recalcular(db, entrada, "correo", invitacion.CorreoEnClaro, nameof(Invitacion.CorreoIdx), (c, v) => c.DeCorreo(v));
                    break;
                case BorradorDePresentacion borrador:
                    Recalcular(
                        db, entrada, "beneficiario_dni", borrador.BeneficiarioDniEnClaro, nameof(BorradorDePresentacion.BeneficiarioDniIdx),
                        (c, v) => c.DeDni(v));
                    break;
                case BeneficiarioDeExpediente beneficiario:
                    Recalcular(db, entrada, "dni", beneficiario.DniEnClaro, nameof(BeneficiarioDeExpediente.DniIdx), (c, v) => c.DeDni(v));
                    break;
                default:
                    break;
            }
        }
    }

    private static void Recalcular(
        MesaPartesDbContext db,
        EntityEntry entrada,
        string columna,
        string? claro,
        string propiedadDelIndice,
        Func<CalculadorDeIndiceCiego, string, string> calcular)
    {
        if (claro is null)
        {
            return;
        }

        var esNuevo = entrada.State == EntityState.Added;
        if (!esNuevo
            && string.Equals(claro, SeguimientoDeTextoEnClaro.Obtener(entrada.Entity, columna), StringComparison.Ordinal))
        {
            return; // sin cambios: el índice ya es el correcto
        }

        var calculador = db.Indices
            ?? throw new InvalidOperationException(
                $"{entrada.Entity.GetType().Name}.{columna} trae texto en claro y el contexto no tiene calculador de índices ciegos.");

        var propiedad = entrada.Property(propiedadDelIndice);
        propiedad.CurrentValue = calcular(calculador, claro);
        if (!esNuevo)
        {
            propiedad.IsModified = true;
        }
    }
}
