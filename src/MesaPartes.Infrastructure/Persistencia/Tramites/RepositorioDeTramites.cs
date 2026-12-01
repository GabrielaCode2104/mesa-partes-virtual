using MesaPartes.Application.Puertos;
using MesaPartes.Application.Tramites;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Tramites;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MesaPartes.Infrastructure.Persistencia.Tramites;

/// <summary>
/// Persistencia de los trámites de la institución del contexto (FR-201 a FR-204). Todo pasa por el filtro global de EF Core y por
/// RLS (principio II): no hay consulta que reciba la institución como parámetro. Una sola unidad de trabajo por solicitud: los
/// cambios y los eventos de auditoría se guardan juntos con <see cref="GuardarCambiosAsync"/>.
/// </summary>
public sealed class RepositorioDeTramites(MesaPartesDbContext db, IContextoDeInstitucion contexto) : IRepositorioDeTramites
{
    private IDbContextTransaction? _transaccion;

    public Task<Tramite?> ObtenerAsync(Guid id, CancellationToken cancelacion)
        => db.Set<Tramite>().Include(t => t.Requisitos).Include(t => t.Ruta).SingleOrDefaultAsync(t => t.Id == id, cancelacion);

    public async Task<IReadOnlyList<Tramite>> ListarAsync(bool soloActivos, CancellationToken cancelacion)
    {
        var consulta = db.Set<Tramite>().Include(t => t.Requisitos).Include(t => t.Ruta).AsSplitQuery().AsQueryable();
        if (soloActivos)
        {
            consulta = consulta.Where(t => t.Activo);
        }

        var tramites = await consulta.ToListAsync(cancelacion);
        return [.. tramites.OrderBy(t => t.Nombre, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("es-PE"), ignoreCase: true))];
    }

    public async Task<bool> NombreEnUsoAsync(string nombre, Guid? exceptoId, CancellationToken cancelacion)
    {
        // Se comparan en memoria como en las áreas: la base garantiza lo mismo con el índice único sobre lower(nombre).
        var existentes = await db.Set<Tramite>().AsNoTracking().Where(t => t.Id != exceptoId).Select(t => t.Nombre).ToListAsync(cancelacion);
        return existentes.Any(existente => string.Equals(existente, nombre, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<IReadOnlyList<AreaDeTramite>> AreasAsync(CancellationToken cancelacion)
    {
        var areas = await db.Set<Area>().AsNoTracking().ToListAsync(cancelacion);
        return [.. areas.Select(a => new AreaDeTramite(a.Id, a.Nombre, a.Activa))];
    }

    public async Task<Guid> ObtenerOCrearAreaAsync(string nombre, CancellationToken cancelacion)
    {
        var existente = (await db.Set<Area>().ToListAsync(cancelacion)).FirstOrDefault(a => Area.MismoNombre(a.Nombre, nombre));
        if (existente is not null)
        {
            if (!existente.Activa)
            {
                existente.Activa = true;
            }

            return existente.Id;
        }

        var creada = Area.Crear(contexto.InstitucionId, nombre, null);
        db.Set<Area>().Add(creada.Valor);
        await db.SaveChangesAsync(cancelacion);
        return creada.Valor.Id;
    }

    public void Agregar(Tramite tramite) => db.Set<Tramite>().Add(tramite);

    public async Task BloquearHorarioAsync(CancellationToken cancelacion)
    {
        _transaccion ??= await db.Database.BeginTransactionAsync(cancelacion);
        await BloqueoDeHorario.TomarAsync(db, contexto.InstitucionId, cancelacion);
    }

    public Task<bool> InstitucionTieneHorarioAsync(CancellationToken cancelacion)
        => db.Set<TramoDeHorario>().AsNoTracking().AnyAsync(cancelacion);

    public async Task<string> TipoDeInstitucionAsync(CancellationToken cancelacion)
    {
        var tipo = await db.Set<Institucion>().AsNoTracking()
            .Where(i => i.Id == contexto.InstitucionId).Select(i => i.Tipo).SingleOrDefaultAsync(cancelacion);
        return tipo ?? Institucion.TipoPublica;
    }

    public async Task<ConfiguracionDeTramites> ObtenerConfiguracionAsync(CancellationToken cancelacion)
    {
        var fila = await db.Set<ConfiguracionDeTramitesInstitucion>().AsNoTracking().SingleOrDefaultAsync(cancelacion);
        return fila is null ? ConfiguracionDeTramites.PorDefecto : new ConfiguracionDeTramites(fila.PlazoSubsanacionDias, fila.UmbralPorVencerDias);
    }

    public void GuardarConfiguracion(ConfiguracionDeTramites configuracion)
    {
        var rastreada = db.Set<ConfiguracionDeTramitesInstitucion>().Local.SingleOrDefault();
        var existente = rastreada ?? db.Set<ConfiguracionDeTramitesInstitucion>().SingleOrDefault();
        if (existente is null)
        {
            db.Set<ConfiguracionDeTramitesInstitucion>().Add(new ConfiguracionDeTramitesInstitucion
            {
                InstitucionId = contexto.InstitucionId,
                PlazoSubsanacionDias = configuracion.PlazoSubsanacionDias,
                UmbralPorVencerDias = configuracion.UmbralPorVencerDias,
            });
            return;
        }

        existente.PlazoSubsanacionDias = configuracion.PlazoSubsanacionDias;
        existente.UmbralPorVencerDias = configuracion.UmbralPorVencerDias;
    }

    public async Task GuardarCambiosAsync(CancellationToken cancelacion)
    {
        await db.SaveChangesAsync(cancelacion);
        if (_transaccion is not null)
        {
            await _transaccion.CommitAsync(cancelacion);
            await _transaccion.DisposeAsync();
            _transaccion = null;
        }
    }
}

/// <summary>
/// Implementación del módulo 2 del puerto que consulta el horario del módulo 1 (FR-264, R-215): total de trámites activos de la
/// institución y los primeros por nombre. Lee dentro de la transacción del que vacía el horario, ya con el bloqueo tomado.
/// </summary>
public sealed class ConsultaDeTramitesActivos(MesaPartesDbContext db) : IConsultaDeTramitesActivos
{
    public async Task<TramitesActivos> ConsultarAsync(int maximo, CancellationToken cancelacion)
    {
        var activos = db.Set<Tramite>().AsNoTracking().Where(t => t.Activo);
        var total = await activos.CountAsync(cancelacion);
        var primeros = await activos.OrderBy(t => t.Nombre).Take(maximo).Select(t => new TramiteActivoResumen(t.Id, t.Nombre)).ToListAsync(cancelacion);
        return new TramitesActivos(total, primeros);
    }
}
