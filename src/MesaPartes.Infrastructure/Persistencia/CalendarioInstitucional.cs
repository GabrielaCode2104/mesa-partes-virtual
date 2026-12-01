using MesaPartes.Application.Administracion;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Seguridad;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>
/// Datos del calendario que se guardan en la caché (T172): tramos y fechas simples. HybridCache serializa los valores también en
/// su nivel de memoria, así que no se cachea el objeto de dominio (<see cref="CalendarioDeLaInstitucion"/>, que no se puede
/// deserializar): se reconstruye a partir de estos datos en cada lectura.
/// </summary>
public sealed record DatosDelCalendario(TramoDeAtencion[] Tramos, DateOnly[] DiasInhabiles);

/// <summary>
/// Calendario de la institución del contexto para los demás módulos (T124, FR-032): horario de atención y días inhábiles, con
/// caché por institución (solo en memoria) que se invalida al cambiarlos.
/// </summary>
public sealed class CalendarioInstitucional(MesaPartesDbContext db, IContextoDeInstitucion contexto, ICacheDeInstitucion cache) : ICalendarioInstitucional
{
    public async Task<CalendarioDeLaInstitucion> ObtenerAsync(CancellationToken cancelacion)
    {
        var institucionId = contexto.InstitucionId;
        var datos = await cache.ObtenerOCrearAsync(
            institucionId,
            ClavesDeCache.Calendario(institucionId),
            async token =>
            {
                var tramos = await db.Set<TramoDeHorario>().AsNoTracking().ToListAsync(token);
                var dias = await db.Set<DiaInhabil>().AsNoTracking().Select(d => d.Fecha).ToListAsync(token);
                return new DatosDelCalendario(
                    [.. tramos.Select(t => new TramoDeAtencion(t.DiaSemana, t.HoraApertura, t.HoraCierre))],
                    [.. dias]);
            },
            ClavesDeCache.VigenciaDeCalendario,
            [ClavesDeCache.EtiquetaDeInstitucion(institucionId)],
            soloEnMemoria: true,
            cancelacion);

        var horario = HorarioDeAtencion.Crear(datos.Tramos);
        return new CalendarioDeLaInstitucion(horario.EsExito ? horario.Valor : HorarioDeAtencion.Crear([]).Valor, datos.DiasInhabiles.ToHashSet());
    }
}

/// <summary>Horario de atención de la institución del contexto (T124, FR-030).</summary>
public sealed class ServicioDeHorario(
    MesaPartesDbContext db, IContextoDeInstitucion contexto, IRegistroDeAuditoria auditoria, ICacheDeInstitucion cache,
    IConsultaDeTramitesActivos tramitesActivos) : IHorarioDeAtencion
{
    public async Task<IReadOnlyList<TramoDeAtencion>> ObtenerAsync(CancellationToken cancelacion)
    {
        var tramos = await db.Set<TramoDeHorario>().AsNoTracking().ToListAsync(cancelacion);
        return [.. tramos
            .Select(t => new TramoDeAtencion(t.DiaSemana, t.HoraApertura, t.HoraCierre))
            .OrderBy(t => t.DiaSemana).ThenBy(t => t.Apertura)];
    }

    public async Task<Resultado<IReadOnlyList<TramoDeAtencion>>> ReemplazarAsync(
        Guid actorId, IReadOnlyList<TramoDeAtencion> tramos, string? direccionIp, CancellationToken cancelacion)
    {
        var horario = HorarioDeAtencion.Crear(tramos);
        if (horario.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<TramoDeAtencion>>(horario.Error!);
        }

        // FR-264 (enmienda 11): un horario sin tramos solo se acepta si la institución no tiene trámites activos. La comprobación y el
        // cambio van en una transacción con el bloqueo compartido con la activación de un trámite (R-215).
        await using var transaccion = horario.Valor.Tramos.Count == 0 ? await db.Database.BeginTransactionAsync(cancelacion) : null;
        if (transaccion is not null)
        {
            await BloqueoDeHorario.TomarAsync(db, contexto.InstitucionId, cancelacion);
            var activos = await tramitesActivos.ConsultarAsync(HorarioConTramitesActivos.MaximoEnLaLista, cancelacion);
            if (activos.Total > 0)
            {
                auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.HorarioActualizacionRechazada, ResultadoDeAuditoria.Fallo)
                {
                    ActorUsuarioId = actorId,
                    ActorRol = Roles.AdministradorDeInstitucion,
                    EntidadTipo = "horario",
                    Motivo = HorarioConTramitesActivos.Codigo,
                    DireccionIp = direccionIp,
                });
                await db.SaveChangesAsync(cancelacion);
                await transaccion.CommitAsync(cancelacion);
                return Resultado.Fallo<IReadOnlyList<TramoDeAtencion>>(HorarioConTramitesActivos.Con(activos));
            }
        }

        // Todo en una sola transacción de SaveChanges: se quita el horario anterior y se agrega el nuevo.
        db.Set<TramoDeHorario>().RemoveRange(await db.Set<TramoDeHorario>().ToListAsync(cancelacion));
        foreach (var tramo in horario.Valor.Tramos)
        {
            db.Set<TramoDeHorario>().Add(new TramoDeHorario
            {
                Id = Guid.CreateVersion7(),
                InstitucionId = contexto.InstitucionId,
                DiaSemana = tramo.DiaSemana,
                HoraApertura = tramo.Apertura,
                HoraCierre = tramo.Cierre,
            });
        }

        auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.HorarioActualizado, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = actorId,
            ActorRol = Roles.AdministradorDeInstitucion,
            EntidadTipo = "horario",
            DireccionIp = direccionIp,
        });
        await db.SaveChangesAsync(cancelacion);
        if (transaccion is not null)
        {
            await transaccion.CommitAsync(cancelacion);
        }

        await cache.InvalidarAsync(contexto.InstitucionId, ClavesDeCache.Calendario(contexto.InstitucionId), cancelacion);
        return Resultado.Exito<IReadOnlyList<TramoDeAtencion>>(horario.Valor.Tramos);
    }
}

/// <summary>Días inhábiles de la institución del contexto (T124, FR-031).</summary>
public sealed class ServicioDeDiasInhabiles(
    MesaPartesDbContext db, IContextoDeInstitucion contexto, IRegistroDeAuditoria auditoria, ICacheDeInstitucion cache, IReloj reloj) : IDiasInhabiles
{
    private static readonly ErrorDeDominio Duplicado = ErrorDeDominio.Conflicto(
        "dia_inhabil_duplicado", "Ya hay un día inhábil registrado en esa fecha. Edítelo o elija otra fecha.");

    private static readonly ErrorDeDominio NoExiste = ErrorDeDominio.NoEncontrado("no_encontrado", "El día inhábil no existe.");

    public async Task<IReadOnlyList<DiaInhabilVista>> ListarAsync(DateOnly? desde, CancellationToken cancelacion)
    {
        var consulta = db.Set<DiaInhabil>().AsNoTracking();
        if (desde is { } fecha)
        {
            consulta = consulta.Where(d => d.Fecha >= fecha);
        }

        return await consulta.OrderBy(d => d.Fecha).Select(d => new DiaInhabilVista(d.Id, d.Fecha, d.Motivo)).ToListAsync(cancelacion);
    }

    public async Task<Resultado<DiaInhabilVista>> CrearAsync(
        Guid actorId, DateOnly fecha, string? motivo, string? direccionIp, CancellationToken cancelacion)
    {
        var creado = DiaInhabil.Crear(fecha, motivo, CalendarioDeLima.Hoy(reloj));
        if (creado.EsFallo)
        {
            return Resultado.Fallo<DiaInhabilVista>(creado.Error!);
        }

        var dia = creado.Valor;
        if (await db.Set<DiaInhabil>().AnyAsync(d => d.Fecha == fecha, cancelacion))
        {
            return Resultado.Fallo<DiaInhabilVista>(Duplicado);
        }

        dia.Id = Guid.CreateVersion7();
        dia.InstitucionId = contexto.InstitucionId;
        db.Set<DiaInhabil>().Add(dia);
        return await GuardarAsync(actorId, CatalogoDeAcciones.DiaInhabilCreado, dia, direccionIp, cancelacion);
    }

    public async Task<Resultado<DiaInhabilVista>> EditarAsync(
        Guid actorId, Guid diaId, DateOnly fecha, string? motivo, string? direccionIp, CancellationToken cancelacion)
    {
        var dia = await db.Set<DiaInhabil>().FirstOrDefaultAsync(d => d.Id == diaId, cancelacion);
        if (dia is null)
        {
            return Resultado.Fallo<DiaInhabilVista>(NoExiste);
        }

        var hoy = CalendarioDeLima.Hoy(reloj);
        if (!DiaInhabil.PuedeModificarse(dia.Fecha, hoy))
        {
            return Resultado.Fallo<DiaInhabilVista>(DiaInhabil.ErrorDeFechaPasada);
        }

        var nuevo = DiaInhabil.Crear(fecha, motivo, hoy);
        if (nuevo.EsFallo)
        {
            return Resultado.Fallo<DiaInhabilVista>(nuevo.Error!);
        }

        if (fecha != dia.Fecha && await db.Set<DiaInhabil>().AnyAsync(d => d.Fecha == fecha, cancelacion))
        {
            return Resultado.Fallo<DiaInhabilVista>(Duplicado);
        }

        dia.Fecha = nuevo.Valor.Fecha;
        dia.Motivo = nuevo.Valor.Motivo;
        return await GuardarAsync(actorId, CatalogoDeAcciones.DiaInhabilEditado, dia, direccionIp, cancelacion);
    }

    public async Task<Resultado> EliminarAsync(Guid actorId, Guid diaId, string? direccionIp, CancellationToken cancelacion)
    {
        var dia = await db.Set<DiaInhabil>().FirstOrDefaultAsync(d => d.Id == diaId, cancelacion);
        if (dia is null)
        {
            return Resultado.Fallo(NoExiste);
        }

        if (!DiaInhabil.PuedeModificarse(dia.Fecha, CalendarioDeLima.Hoy(reloj)))
        {
            return Resultado.Fallo(DiaInhabil.ErrorDeFechaPasada);
        }

        db.Set<DiaInhabil>().Remove(dia);
        var resultado = await GuardarAsync(actorId, CatalogoDeAcciones.DiaInhabilEliminado, dia, direccionIp, cancelacion);
        return resultado.EsFallo ? Resultado.Fallo(resultado.Error!) : Resultado.Exito();
    }

    private async Task<Resultado<DiaInhabilVista>> GuardarAsync(
        Guid actorId, string accion, DiaInhabil dia, string? direccionIp, CancellationToken cancelacion)
    {
        auditoria.Registrar(new SolicitudDeAuditoria(accion, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = actorId,
            ActorRol = Roles.AdministradorDeInstitucion,
            EntidadTipo = "dia_inhabil",
            EntidadId = dia.Id,
            DireccionIp = direccionIp,
        });
        try
        {
            await db.SaveChangesAsync(cancelacion);
        }
        catch (DbUpdateException excepcion) when (excepcion.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Resultado.Fallo<DiaInhabilVista>(Duplicado);
        }

        await cache.InvalidarAsync(contexto.InstitucionId, ClavesDeCache.Calendario(contexto.InstitucionId), cancelacion);
        return Resultado.Exito(new DiaInhabilVista(dia.Id, dia.Fecha, dia.Motivo));
    }
}
