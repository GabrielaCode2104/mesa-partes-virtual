using System.Globalization;
using MesaPartes.Application.Administracion;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Seguridad;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>Áreas de la institución del contexto (T123, FR-027). El filtro global de la institución decide qué áreas ve cada consulta.</summary>
public sealed class ServicioDeAreas(MesaPartesDbContext db, IContextoDeInstitucion contexto, IRegistroDeAuditoria auditoria) : IAreas
{
    private static readonly ErrorDeDominio Duplicada = ErrorDeDominio.Conflicto(
        "area_duplicada", "Ya existe un área con ese nombre en la institución. Elija otro nombre.");

    private static readonly ErrorDeDominio NoExiste = ErrorDeDominio.NoEncontrado("no_encontrado", "El área no existe en esta institución.");

    private static readonly CompareInfo Comparador = CultureInfo.GetCultureInfo("es-PE").CompareInfo;

    public async Task<IReadOnlyList<AreaVista>> ListarAsync(CancellationToken cancelacion)
    {
        var areas = await db.Set<Area>().AsNoTracking().ToListAsync(cancelacion);
        var personas = await PersonasQueAtiendenAsync(null, cancelacion);
        return [.. areas
            .OrderBy(a => a.Nombre, Comparer<string>.Create((x, y) => Comparador.Compare(x, y, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace)))
            .Select(a => Vista(a) with { PersonasQueAtienden = personas.GetValueOrDefault(a.Id) })];
    }

    /// <summary>
    /// Personas que atienden cada área: perfiles activos de responsable de área o de director con esa área (enmienda 19 del módulo 2,
    /// FR-293), la misma regla con la que gestión decide si un área está atendida. El filtro global pone la institución.
    /// </summary>
    private async Task<Dictionary<Guid, int>> PersonasQueAtiendenAsync(Guid? areaId, CancellationToken cancelacion)
        => await db.Set<PerfilPersonal>().AsNoTracking()
            .Where(p => p.Estado == EstadoDePerfil.Activo && p.AreaId != null && (areaId == null || p.AreaId == areaId)
                && (p.Rol == Roles.ResponsableDeArea || p.Rol == Roles.Director))
            .GroupBy(p => p.AreaId!.Value)
            .Select(g => new { Area = g.Key, Personas = g.Select(p => p.UsuarioId).Distinct().Count() })
            .ToDictionaryAsync(g => g.Area, g => g.Personas, cancelacion);

    public async Task<Resultado<AreaVista>> CrearAsync(
        Guid actorId, string? nombre, string? descripcion, string? direccionIp, CancellationToken cancelacion)
    {
        var creada = Area.Crear(contexto.InstitucionId, nombre, descripcion);
        if (creada.EsFallo)
        {
            return Resultado.Fallo<AreaVista>(creada.Error!);
        }

        var area = creada.Valor;
        if (await ExisteElNombreAsync(area.Nombre, null, cancelacion))
        {
            return Resultado.Fallo<AreaVista>(Duplicada);
        }

        db.Set<Area>().Add(area);
        return await GuardarAsync(actorId, CatalogoDeAcciones.AreaCreada, area, direccionIp, cancelacion);
    }

    public async Task<Resultado<AreaVista>> EditarAsync(
        Guid actorId, Guid areaId, string? nombre, string? descripcion, string? direccionIp, CancellationToken cancelacion)
    {
        var area = await db.Set<Area>().FirstOrDefaultAsync(a => a.Id == areaId, cancelacion);
        if (area is null)
        {
            return Resultado.Fallo<AreaVista>(NoExiste);
        }

        var editada = area.Editar(nombre, descripcion);
        if (editada.EsFallo)
        {
            return Resultado.Fallo<AreaVista>(editada.Error!);
        }

        if (await ExisteElNombreAsync(area.Nombre, area.Id, cancelacion))
        {
            db.Entry(area).State = EntityState.Unchanged; // descarta el cambio de nombre
            return Resultado.Fallo<AreaVista>(Duplicada);
        }

        return await GuardarAsync(actorId, CatalogoDeAcciones.AreaEditada, area, direccionIp, cancelacion);
    }

    public async Task<Resultado> DesactivarAsync(Guid actorId, Guid areaId, string? direccionIp, CancellationToken cancelacion)
    {
        var area = await db.Set<Area>().FirstOrDefaultAsync(a => a.Id == areaId, cancelacion);
        if (area is null)
        {
            return Resultado.Fallo(NoExiste);
        }

        area.Desactivar();
        var resultado = await GuardarAsync(actorId, CatalogoDeAcciones.AreaDesactivada, area, direccionIp, cancelacion);
        return resultado.EsFallo ? Resultado.Fallo(resultado.Error!) : Resultado.Exito();
    }

    /// <summary>
    /// Compara en memoria con <see cref="Area.MismoNombre"/>: las áreas de una institución son pocas y así la regla es la del dominio.
    /// El índice único <c>(institucion_id, lower(nombre))</c> sigue siendo la garantía ante solicitudes simultáneas.
    /// </summary>
    private async Task<bool> ExisteElNombreAsync(string nombre, Guid? salvo, CancellationToken cancelacion)
    {
        var existentes = await db.Set<Area>().AsNoTracking().Where(a => a.Id != salvo).Select(a => a.Nombre).ToListAsync(cancelacion);
        return existentes.Any(existente => Area.MismoNombre(existente, nombre));
    }

    private async Task<Resultado<AreaVista>> GuardarAsync(
        Guid actorId, string accion, Area area, string? direccionIp, CancellationToken cancelacion)
    {
        auditoria.Registrar(new SolicitudDeAuditoria(accion, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = actorId,
            ActorRol = Roles.AdministradorDeInstitucion,
            EntidadTipo = "area",
            EntidadId = area.Id,
            DireccionIp = direccionIp,
        });
        try
        {
            await db.SaveChangesAsync(cancelacion);
        }
        catch (DbUpdateException excepcion) when (excepcion.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Resultado.Fallo<AreaVista>(Duplicada); // dos solicitudes simultáneas con el mismo nombre
        }

        var personas = await PersonasQueAtiendenAsync(area.Id, cancelacion);
        return Resultado.Exito(Vista(area) with { PersonasQueAtienden = personas.GetValueOrDefault(area.Id) });
    }

    private static AreaVista Vista(Area a) => new(a.Id, a.Nombre, a.Descripcion, a.Activa);
}
