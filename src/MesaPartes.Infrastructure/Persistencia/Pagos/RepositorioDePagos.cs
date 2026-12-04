using MesaPartes.Application.Pagos;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Pagos;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace MesaPartes.Infrastructure.Persistencia.Pagos;

/// <summary>
/// Persistencia de los pagos (T272) en la institución activa: el filtro global y RLS limitan todas las consultas. La notificación
/// usa una transacción con el pago y el expediente bloqueados (<c>FOR UPDATE</c>) y confirma insertando el evento con
/// <c>ON CONFLICT DO NOTHING</c>: si el evento ya existía, revierte todo y olvida los cambios (R-202).
/// </summary>
public sealed class RepositorioDePagos(MesaPartesDbContext db) : IRepositorioDePagos
{
    private IDbContextTransaction? _transaccion;

    public Task<Expediente?> ExpedienteDelSolicitanteAsync(Guid expedienteId, Guid solicitanteId, CancellationToken cancelacion)
        => db.Set<Expediente>().AsNoTracking().SingleOrDefaultAsync(e => e.Id == expedienteId && e.SolicitanteId == solicitanteId, cancelacion);

    public async Task<bool> InstitucionActivaAsync(CancellationToken cancelacion)
        => await DatoDeInstitucionAsync(i => i.Estado, cancelacion) == Institucion.EstadoActiva;

    public Task<string> SubdominioAsync(CancellationToken cancelacion) => DatoDeInstitucionAsync(i => i.Subdominio, cancelacion);

    public Task<string> NombreDeInstitucionAsync(CancellationToken cancelacion) => DatoDeInstitucionAsync(i => i.Nombre, cancelacion);

    public Task<CredencialesDePago?> CredencialesAsync(CancellationToken cancelacion)
        => db.Set<CredencialesDePago>().AsNoTracking().SingleOrDefaultAsync(cancelacion);

    public async Task GuardarCredencialesAsync(CredencialesDePago credenciales, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(credenciales);
        var actuales = await db.Set<CredencialesDePago>().SingleOrDefaultAsync(cancelacion);
        if (actuales is null)
        {
            db.Add(credenciales);
        }
        else
        {
            // Rotación: se reemplazan los valores en la misma fila (una por institución) y se vuelven a cifrar.
            actuales.Modo = credenciales.Modo;
            actuales.AccessTokenEnClaro = credenciales.AccessTokenEnClaro;
            actuales.WebhookSecretEnClaro = credenciales.WebhookSecretEnClaro;
            actuales.TokenFin = credenciales.TokenFin;
            actuales.VerificadoEn = credenciales.VerificadoEn;
            actuales.ActualizadoPor = credenciales.ActualizadoPor;
            actuales.ActualizadoEn = credenciales.ActualizadoEn;
        }

        await db.SaveChangesAsync(cancelacion);
    }

    public void Agregar(Pago pago) => db.Add(pago);

    public Task GuardarCambiosAsync(CancellationToken cancelacion) => db.SaveChangesAsync(cancelacion);

    public Task<Pago?> PendienteConOrdenAsync(Guid expedienteId, CancellationToken cancelacion)
        => db.Set<Pago>()
            .Where(p => p.ExpedienteId == expedienteId && p.Estado == EstadoDePago.Pendiente && p.UrlDePago != null)
            .SingleOrDefaultAsync(cancelacion);

    /// <summary>
    /// T385 (enmienda 10): si otra solicitud ya guardó un pendiente con orden para el expediente, PostgreSQL rechaza la inserción
    /// con <c>23505</c> sobre <see cref="PagoConfiguracion.IndicePendienteConOrden"/>. Se limpia la unidad de trabajo (el intento
    /// y su auditoría no se guardan) y se devuelve falso para que el caso de uso lea el intento ganador.
    /// </summary>
    public async Task<bool> GuardarIntentoNuevoAsync(Pago pago, CancellationToken cancelacion)
    {
        db.Add(pago);
        try
        {
            await db.SaveChangesAsync(cancelacion);
            return true;
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: PagoConfiguracion.IndicePendienteConOrden,
        })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task<IReadOnlyList<Pago>> IntentosAsync(Guid expedienteId, CancellationToken cancelacion)
        => await db.Set<Pago>().AsNoTracking()
            .Where(p => p.ExpedienteId == expedienteId)
            .OrderByDescending(p => p.CreadoEn).ThenByDescending(p => p.Id)
            .ToListAsync(cancelacion);

    public async Task<Guid?> ConstanciaDePagoAsync(Guid expedienteId, CancellationToken cancelacion)
        => await db.Set<Constancia>().AsNoTracking()
            .Where(c => c.ExpedienteId == expedienteId && c.Tipo == TipoDeConstancia.Pago)
            .OrderByDescending(c => c.EmitidaEn)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(cancelacion);

    public Task<bool> EventoRegistradoAsync(string ordenId, string xRequestId, CancellationToken cancelacion)
        => db.Set<EventoDePago>().AsNoTracking().AnyAsync(e => e.OrdenId == ordenId && e.XRequestId == xRequestId, cancelacion);

    public async Task IniciarTransaccionAsync(CancellationToken cancelacion)
    {
        if (_transaccion is not null)
        {
            throw new InvalidOperationException("Ya hay una notificación en curso en esta unidad de trabajo.");
        }

        _transaccion = await db.Database.BeginTransactionAsync(cancelacion);
    }

    public async Task<Pago?> PagoParaActualizarAsync(Guid pagoId, CancellationToken cancelacion)
    {
        ExigirTransaccion();
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM pagos WHERE id = {pagoId} FOR UPDATE", cancelacion);
        return await db.Set<Pago>().SingleOrDefaultAsync(p => p.Id == pagoId, cancelacion);
    }

    public async Task<Expediente?> ExpedienteParaActualizarAsync(Guid expedienteId, CancellationToken cancelacion)
    {
        ExigirTransaccion();
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM expedientes WHERE id = {expedienteId} FOR UPDATE", cancelacion);
        return await db.Set<Expediente>().SingleOrDefaultAsync(e => e.Id == expedienteId, cancelacion);
    }

    public Task<bool> HayOtroPagoAprobadoAsync(Guid expedienteId, Guid pagoId, CancellationToken cancelacion)
        => db.Set<Pago>().AsNoTracking().AnyAsync(
            p => p.ExpedienteId == expedienteId && p.Id != pagoId && p.Estado == EstadoDePago.Aprobado && !p.RequiereReembolso, cancelacion);

    public async Task<int> SiguienteSecuenciaAsync(Guid expedienteId, CancellationToken cancelacion)
        => 1 + (await db.Set<Movimiento>().AsNoTracking().Where(m => m.ExpedienteId == expedienteId).MaxAsync(m => (int?)m.Secuencia, cancelacion) ?? 0);

    public async Task<string?> CorreoDelSolicitanteAsync(Guid solicitanteId, CancellationToken cancelacion)
    {
        var institucion = db.InstitucionActual;
        var usuario = await db.Set<Usuario>().AsNoTracking().SingleOrDefaultAsync(u => u.Id == solicitanteId && u.InstitucionId == institucion, cancelacion);
        return usuario?.Correo;
    }

    public void Agregar(Movimiento movimiento) => db.Add(movimiento);

    public void Agregar(Constancia constancia) => db.Add(constancia);

    public async Task<bool> ConfirmarConEventoAsync(EventoDePago evento, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(evento);
        var transaccion = _transaccion ?? throw new InvalidOperationException("No hay una notificación en curso.");
        _transaccion = null;
        await using (transaccion)
        {
            var insertadas = await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO eventos_pago (id, institucion_id, orden_id, x_request_id, resultado, recibido_en)
                VALUES ({evento.Id}, {evento.InstitucionId}, {evento.OrdenId}, {evento.XRequestId}, {evento.Resultado}, {evento.RecibidoEn})
                ON CONFLICT (institucion_id, orden_id, x_request_id) DO NOTHING
                """,
                cancelacion);
            if (insertadas == 0)
            {
                // Otra ejecución ya confirmó el mismo mensaje: nada de esta se guarda (ni avisos de la bandeja de salida).
                await transaccion.RollbackAsync(CancellationToken.None);
                db.ChangeTracker.Clear();
                return false;
            }

            await db.SaveChangesAsync(cancelacion);
            await transaccion.CommitAsync(cancelacion);
            return true;
        }
    }

    private void ExigirTransaccion()
    {
        if (_transaccion is null)
        {
            throw new InvalidOperationException("El bloqueo de fila exige una transacción abierta.");
        }
    }

    private async Task<string> DatoDeInstitucionAsync(System.Linq.Expressions.Expression<Func<Institucion, string>> dato, CancellationToken cancelacion)
    {
        var institucion = db.InstitucionActual;
        return await db.Set<Institucion>().AsNoTracking().Where(i => i.Id == institucion).Select(dato).SingleAsync(cancelacion);
    }
}
