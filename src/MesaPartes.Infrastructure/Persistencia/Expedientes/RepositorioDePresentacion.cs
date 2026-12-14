using MesaPartes.Application.Presentacion;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Pagos;
using MesaPartes.Domain.Tramites;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace MesaPartes.Infrastructure.Persistencia.Expedientes;

/// <summary>
/// Persistencia de la presentación (T252, FR-207 a FR-214). Todo pasa por el filtro global de EF Core y por RLS (principio II);
/// la institución y el usuario se leen con su identificador sobre la institución activa del contexto. El cifrado de los datos
/// del estudiante y del nombre del archivo lo hacen los interceptores al guardar. La presentación usa su propia transacción con
/// el contador (R-204): si otra solicitud ya presentó con la misma clave, se revierte entera y el número no se consume.
/// </summary>
public sealed class RepositorioDePresentacion(MesaPartesDbContext db) : IRepositorioDePresentacion
{
    private const string IndiceDeClaveDeSolicitud = "ux_expedientes_institucion_solicitante_clave";

    private IDbContextTransaction? _transaccion;

    public async Task<SolicitanteDePresentacion?> SolicitanteAsync(Guid id, CancellationToken cancelacion)
    {
        var institucion = db.InstitucionActual;
        var usuario = await db.Set<Usuario>().AsNoTracking().SingleOrDefaultAsync(u => u.Id == id && u.InstitucionId == institucion, cancelacion);
        return usuario is { Dni: { } dni, Nombres: { } nombres, Correo: { } correo }
            ? new SolicitanteDePresentacion(usuario.Id, dni, nombres, correo)
            : null;
    }

    public async Task<bool> InstitucionActivaAsync(CancellationToken cancelacion)
    {
        var institucion = db.InstitucionActual;
        var estado = await db.Set<Institucion>().AsNoTracking().Where(i => i.Id == institucion).Select(i => i.Estado).SingleOrDefaultAsync(cancelacion);
        return estado == Institucion.EstadoActiva;
    }

    public async Task<string> NombreDeInstitucionAsync(CancellationToken cancelacion)
    {
        var institucion = db.InstitucionActual;
        return await db.Set<Institucion>().AsNoTracking().Where(i => i.Id == institucion).Select(i => i.Nombre).SingleAsync(cancelacion);
    }

    public Task<Tramite?> TramiteAsync(Guid id, CancellationToken cancelacion)
        => db.Set<Tramite>().AsNoTracking().Include(t => t.Requisitos).Include(t => t.Ruta).AsSplitQuery().SingleOrDefaultAsync(t => t.Id == id, cancelacion);

    public async Task<string> NombreDeAreaAsync(Guid areaId, CancellationToken cancelacion)
        => await db.Set<Area>().AsNoTracking().Where(a => a.Id == areaId).Select(a => a.Nombre).SingleOrDefaultAsync(cancelacion) ?? string.Empty;

    public Task<BorradorDePresentacion?> BorradorAsync(Guid id, CancellationToken cancelacion)
        => db.Set<BorradorDePresentacion>().SingleOrDefaultAsync(b => b.Id == id, cancelacion);

    public async Task<IReadOnlyList<Adjunto>> AdjuntosDelBorradorAsync(Guid borradorId, CancellationToken cancelacion)
        => await db.Set<Adjunto>().Where(a => a.BorradorId == borradorId).OrderBy(a => a.SubidoEn).ThenBy(a => a.Id).ToListAsync(cancelacion);

    public void Agregar(BorradorDePresentacion borrador) => db.Add(borrador);

    public void Agregar(Adjunto adjunto) => db.Add(adjunto);

    public void Quitar(Adjunto adjunto) => db.Remove(adjunto);

    public void Quitar(BorradorDePresentacion borrador) => db.Remove(borrador);

    public Task GuardarCambiosAsync(CancellationToken cancelacion) => db.SaveChangesAsync(cancelacion);

    /// <summary>T371 (FR-285): el filtro de la institución activa lo pone el filtro global y RLS, como en las demás consultas.</summary>
    public Task<Expediente?> PresentadoDesdeBorradorAsync(Guid solicitanteId, Guid borradorId, CancellationToken cancelacion)
        => db.Set<Expediente>().AsNoTracking()
            .FirstOrDefaultAsync(e => e.SolicitanteId == solicitanteId && e.BorradorOrigenId == borradorId, cancelacion);

    public async Task<PresentacionExistente?> PresentadoConClaveAsync(Guid solicitanteId, Guid claveSolicitud, CancellationToken cancelacion)
    {
        var expediente = await db.Set<Expediente>().AsNoTracking()
            .SingleOrDefaultAsync(e => e.SolicitanteId == solicitanteId && e.ClaveSolicitud == claveSolicitud, cancelacion);
        if (expediente is null)
        {
            return null;
        }

        var constancia = await db.Set<Constancia>().AsNoTracking()
            .Where(c => c.ExpedienteId == expediente.Id && c.Tipo == TipoDeConstancia.Presentacion)
            .Select(c => c.Id)
            .SingleAsync(cancelacion);
        return new PresentacionExistente(expediente, constancia);
    }

    public async Task<NumeroDeExpediente> IniciarPresentacionAsync(DateTimeOffset ahora, CancellationToken cancelacion)
    {
        if (_transaccion is not null)
        {
            throw new InvalidOperationException("Ya hay una presentación en curso en esta unidad de trabajo.");
        }

        _transaccion = await db.Database.BeginTransactionAsync(cancelacion);
        return await new ContadorDeExpedientes(db).SiguienteAsync(ahora, cancelacion);
    }

    public void AgregarPresentacion(ExpedientePresentado presentado, BeneficiarioDeExpediente beneficiario, Constancia constancia)
    {
        ArgumentNullException.ThrowIfNull(presentado);
        db.Add(presentado.Expediente);
        db.Add(presentado.Movimiento);
        db.Add(beneficiario);
        db.Add(constancia);
    }

    public async Task<bool> ConfirmarPresentacionAsync(CancellationToken cancelacion)
    {
        var transaccion = _transaccion ?? throw new InvalidOperationException("No hay una presentación en curso.");
        _transaccion = null;
        await using (transaccion)
        {
            try
            {
                await db.SaveChangesAsync(cancelacion);
                await transaccion.CommitAsync(cancelacion);
                return true;
            }
            catch (DbUpdateException excepcion) when (excepcion.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: IndiceDeClaveDeSolicitud,
            })
            {
                // Otra solicitud con la misma clave confirmó primero: se revierte todo (número incluido) y se olvidan los cambios.
                await transaccion.RollbackAsync(CancellationToken.None);
                db.ChangeTracker.Clear();
                return false;
            }
        }
    }
}

/// <summary>
/// Lectura de los expedientes de la institución activa para el administrado (T252, FR-215, FR-233, FR-244): filtro global y RLS;
/// los datos del estudiante se descifran al materializar.
/// </summary>
public sealed class RepositorioDeExpedientes(MesaPartesDbContext db) : Application.Expedientes.IRepositorioDeExpedientes
{
    public async Task<(IReadOnlyList<Expediente> Expedientes, int Total)> DelSolicitanteAsync(
        Guid solicitanteId, int saltar, int tomar, CancellationToken cancelacion)
    {
        var consulta = db.Set<Expediente>().AsNoTracking().Where(e => e.SolicitanteId == solicitanteId);
        var total = await consulta.CountAsync(cancelacion);
        var expedientes = await consulta
            .OrderByDescending(e => e.PresentadoEn).ThenByDescending(e => e.Anio).ThenByDescending(e => e.Numero)
            .Skip(saltar).Take(tomar)
            .ToListAsync(cancelacion);
        return (expedientes, total);
    }

    public Task<Expediente?> ExpedienteAsync(Guid id, CancellationToken cancelacion)
        => db.Set<Expediente>().AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, cancelacion);

    public async Task<IReadOnlyDictionary<Guid, BeneficiarioDeExpediente>> BeneficiariosAsync(
        IReadOnlyCollection<Guid> expedienteIds, CancellationToken cancelacion)
        => await db.Set<BeneficiarioDeExpediente>().AsNoTracking()
            .Where(b => expedienteIds.Contains(b.ExpedienteId))
            .ToDictionaryAsync(b => b.ExpedienteId, cancelacion);

    public async Task<IReadOnlyDictionary<Guid, DateTimeOffset>> UltimosMovimientosAsync(
        IReadOnlyCollection<Guid> expedienteIds, CancellationToken cancelacion)
        => await db.Set<Movimiento>().AsNoTracking()
            .Where(m => expedienteIds.Contains(m.ExpedienteId))
            .GroupBy(m => m.ExpedienteId)
            .Select(g => new { g.Key, Ultimo = g.Max(m => m.OcurridoEn) })
            .ToDictionaryAsync(x => x.Key, x => x.Ultimo, cancelacion);

    /// <summary>
    /// T363 (FR-278): el último intento de cada expediente decide si hay pago en curso, con la misma regla de vigencia que
    /// <see cref="Pago.EstaVigente"/>. Los intentos de un expediente son pocos, así que se leen y se eligen en memoria.
    /// </summary>
    public async Task<IReadOnlySet<Guid>> ConPagoEnCursoAsync(IReadOnlyCollection<Guid> expedienteIds, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        var pagos = await db.Set<Pago>().AsNoTracking()
            .Where(p => expedienteIds.Contains(p.ExpedienteId))
            .ToListAsync(cancelacion);
        return pagos
            .GroupBy(p => p.ExpedienteId)
            .Select(g => g.OrderByDescending(p => p.CreadoEn).ThenByDescending(p => p.Id).First())
            .Where(p => p.EstaVigente(ahora))
            .Select(p => p.ExpedienteId)
            .ToHashSet();
    }

    public async Task<IReadOnlyList<Constancia>> ConstanciasAsync(Guid expedienteId, CancellationToken cancelacion)
        => await db.Set<Constancia>().AsNoTracking()
            .Where(c => c.ExpedienteId == expedienteId)
            .OrderBy(c => c.EmitidaEn).ThenBy(c => c.Id)
            .ToListAsync(cancelacion);

    public async Task<IReadOnlyList<Application.Expedientes.ConstanciaDeExpediente>> ConstanciasDelSolicitanteAsync(Guid solicitanteId, CancellationToken cancelacion)
    {
        // Filtro global de la institución activa y RLS en las dos tablas; el mismo criterio que el contador «documentos».
        var filas = await (
            from c in db.Set<Constancia>().AsNoTracking()
            join e in db.Set<Expediente>().AsNoTracking() on c.ExpedienteId equals e.Id
            where e.SolicitanteId == solicitanteId
            select new { Constancia = c, Expediente = e })
            .ToListAsync(cancelacion);
        return [.. filas.Select(f => new Application.Expedientes.ConstanciaDeExpediente(f.Constancia, f.Expediente))];
    }

    public Task<Constancia?> ConstanciaAsync(Guid id, CancellationToken cancelacion)
        => db.Set<Constancia>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, cancelacion);

    /// <summary>Pagos de la institución activa (filtro global y RLS) por identificador, para las constancias de pago (T369).</summary>
    public async Task<IReadOnlyDictionary<Guid, Pago>> PagosAsync(IReadOnlyCollection<Guid> pagoIds, CancellationToken cancelacion)
        => await db.Set<Pago>().AsNoTracking().Where(p => pagoIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, cancelacion);

    public Task<Adjunto?> AdjuntoAsync(Guid expedienteId, Guid adjuntoId, CancellationToken cancelacion)
        => db.Set<Adjunto>().AsNoTracking().SingleOrDefaultAsync(a => a.Id == adjuntoId && a.ExpedienteId == expedienteId, cancelacion);

    public Task<Observacion?> ObservacionPendienteAsync(Guid expedienteId, CancellationToken cancelacion)
        => db.Set<Observacion>().AsNoTracking()
            .Where(o => o.ExpedienteId == expedienteId && o.Estado == EstadoDeObservacion.Pendiente)
            .OrderByDescending(o => o.ObservadaEn)
            .FirstOrDefaultAsync(cancelacion);

    /// <summary>Cuándo surte efecto la notificación de la observación (enmienda 20); nulo si no se notificó en la casilla.</summary>
    public Task<DateTimeOffset?> SurteEfectoDeLaObservacionAsync(Guid observacionId, CancellationToken cancelacion)
        => db.Set<Domain.Notificaciones.NotificacionDeCasilla>().AsNoTracking()
            .Where(n => n.ObservacionId == observacionId)
            .Select(n => (DateTimeOffset?)n.SurteEfectoEn)
            .SingleOrDefaultAsync(cancelacion);

    /// <summary>El documento firmado que se notificó en la casilla (enmienda 23, T444); nulo si la respuesta no se notificó.</summary>
    public Task<Guid?> DocumentoNotificadoAsync(Guid expedienteId, CancellationToken cancelacion)
        => db.Set<Domain.Notificaciones.NotificacionDeCasilla>().AsNoTracking()
            .Where(n => n.ExpedienteId == expedienteId && n.Tipo == Domain.Notificaciones.TipoDeNotificacion.Respuesta)
            .Select(n => n.AdjuntoId)
            .SingleOrDefaultAsync(cancelacion);

    /// <summary>El PDF entregable de la respuesta notificada (T497); nulo si no se notificó o no tiene entregable.</summary>
    public async Task<Application.Expedientes.EntregableDeRespuesta?> EntregableNotificadoAsync(Guid expedienteId, CancellationToken cancelacion)
    {
        var entregable = await db.Set<Domain.Notificaciones.NotificacionDeCasilla>().AsNoTracking()
            .Where(n => n.ExpedienteId == expedienteId && n.Tipo == Domain.Notificaciones.TipoDeNotificacion.Respuesta
                && n.EntregableClaveObjeto != null)
            .Select(n => new { n.Id, Clave = n.EntregableClaveObjeto! })
            .SingleOrDefaultAsync(cancelacion);
        return entregable is null ? null : new Application.Expedientes.EntregableDeRespuesta(entregable.Id, entregable.Clave);
    }

    /// <summary>Notificaciones de la institución activa por identificador, para las constancias de notificación (enmienda 20).</summary>
    public async Task<IReadOnlyDictionary<Guid, Domain.Notificaciones.NotificacionDeCasilla>> NotificacionesAsync(
        IReadOnlyCollection<Guid> notificacionIds, CancellationToken cancelacion)
        => await db.Set<Domain.Notificaciones.NotificacionDeCasilla>().AsNoTracking()
            .Where(n => notificacionIds.Contains(n.Id))
            .ToDictionaryAsync(n => n.Id, cancelacion);

    public async Task<string> NombreDeInstitucionAsync(CancellationToken cancelacion)
    {
        var institucion = db.InstitucionActual;
        return await db.Set<Institucion>().AsNoTracking().Where(i => i.Id == institucion).Select(i => i.Nombre).SingleAsync(cancelacion);
    }

    public Task GuardarCambiosAsync(CancellationToken cancelacion) => db.SaveChangesAsync(cancelacion);
}
