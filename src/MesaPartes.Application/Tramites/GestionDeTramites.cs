using System.Globalization;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tramites;

/// <summary>
/// Casos de uso del catálogo de trámites (FR-201 a FR-206, FR-253, FR-260, FR-271, FR-274): validan con el dominio, comprueban
/// el horario de la institución, auditan sin datos personales y guardan en una sola unidad de trabajo.
/// </summary>
public sealed class GestionDeTramites(
    IRepositorioDeTramites repositorio,
    IRegistroDeAuditoria auditoria,
    IContextoDeInstitucion contexto) : ITramites
{
    private const string EntidadTipo = "tramite";

    private static readonly ErrorDeDominio NoExiste = ErrorDeDominio.NoEncontrado("no_encontrado", "El trámite no existe en esta institución.");

    private static readonly ErrorDeDominio Duplicado = ErroresDelModuloDos.TramiteDuplicado;

    private static readonly ErrorDeDominio AreaInvalida = ErrorDeDominio.Validacion(
        "area_invalida", "Elija un área activa de la institución para el trámite y para cada paso de la ruta.");

    private static readonly ErrorDeDominio CostoInvalido = ErrorDeDominio.Validacion(
        "validacion", "Escriba el costo en soles con hasta dos decimales, por ejemplo 15.00.");

    private static readonly ErrorDeDominio ConfiguracionInvalida = ErrorDeDominio.Validacion(
        "validacion",
        $"El plazo de subsanación debe estar entre {ConfiguracionDeTramites.PlazoDeSubsanacionMinimo} y {ConfiguracionDeTramites.PlazoDeSubsanacionMaximo} " +
        $"días hábiles y el umbral de «por vencer» entre 0 y {ConfiguracionDeTramites.UmbralMaximo}.");

    public async Task<CatalogoPublico> CatalogoPublicoAsync(CancellationToken cancelacion)
    {
        var tramites = await repositorio.ListarAsync(soloActivos: true, cancelacion);
        var areas = await NombresDeAreasAsync(cancelacion);
        var tipo = await repositorio.TipoDeInstitucionAsync(cancelacion);
        return new CatalogoPublico(RotuloDelCatalogo.Para(tipo), [.. tramites.Select(t => VistaPublica(t, areas))]);
    }

    public async Task<Resultado<TramitePublicoVista>> ObtenerPublicoAsync(Guid id, CancellationToken cancelacion)
    {
        var tramite = await repositorio.ObtenerAsync(id, cancelacion);
        if (tramite is not { Activo: true })
        {
            return Resultado.Fallo<TramitePublicoVista>(NoExiste);
        }

        return Resultado.Exito(VistaPublica(tramite, await NombresDeAreasAsync(cancelacion)));
    }

    public async Task<IReadOnlyList<TramiteAdminVista>> ListarAdminAsync(CancellationToken cancelacion)
    {
        var tramites = await repositorio.ListarAsync(soloActivos: false, cancelacion);
        var areas = await NombresDeAreasAsync(cancelacion);
        return [.. tramites.Select(t => VistaAdmin(t, areas))];
    }

    public async Task<Resultado<TramiteAdminVista>> ObtenerAdminAsync(Guid id, CancellationToken cancelacion)
    {
        var tramite = await repositorio.ObtenerAsync(id, cancelacion);
        return tramite is null
            ? Resultado.Fallo<TramiteAdminVista>(NoExiste)
            : Resultado.Exito(VistaAdmin(tramite, await NombresDeAreasAsync(cancelacion)));
    }

    public async Task<Resultado<TramiteGuardado>> CrearAsync(
        Guid actorId, EntradaDeTramite entrada, string? direccionIp, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(entrada);

        var validada = await ValidarEntradaAsync(entrada, cancelacion);
        if (validada.EsFallo)
        {
            return Resultado.Fallo<TramiteGuardado>(validada.Error!);
        }

        var creado = Tramite.Crear(
            contexto.InstitucionId, entrada.Nombre ?? string.Empty, entrada.Descripcion ?? string.Empty, validada.Valor, entrada.PlazoDiasHabiles,
            entrada.AreaId, entrada.Requisitos, entrada.Ruta);
        if (creado.EsFallo)
        {
            return Resultado.Fallo<TramiteGuardado>(creado.Error!);
        }

        var tramite = creado.Valor;
        if (await repositorio.NombreEnUsoAsync(tramite.Nombre, null, cancelacion))
        {
            return Resultado.Fallo<TramiteGuardado>(Duplicado);
        }

        if (entrada.Activo)
        {
            var activado = tramite.Activar(await TieneHorarioBajoBloqueoAsync(cancelacion));
            if (activado.EsFallo)
            {
                return Resultado.Fallo<TramiteGuardado>(activado.Error!);
            }
        }

        repositorio.Agregar(tramite);
        Auditar(CatalogoDeAcciones.TramiteCreado, actorId, tramite.Id, direccionIp);
        if (tramite.Activo)
        {
            Auditar(CatalogoDeAcciones.TramiteActivado, actorId, tramite.Id, direccionIp);
        }

        return await GuardarAsync(tramite, entrada, actorId, direccionIp, cancelacion);
    }

    public async Task<Resultado<TramiteGuardado>> EditarAsync(
        Guid actorId, Guid id, EntradaDeTramite entrada, string? direccionIp, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(entrada);

        var tramite = await repositorio.ObtenerAsync(id, cancelacion);
        if (tramite is null)
        {
            return Resultado.Fallo<TramiteGuardado>(NoExiste);
        }

        var validada = await ValidarEntradaAsync(entrada, cancelacion);
        if (validada.EsFallo)
        {
            return Resultado.Fallo<TramiteGuardado>(validada.Error!);
        }

        if (await repositorio.NombreEnUsoAsync((entrada.Nombre ?? string.Empty).Trim(), id, cancelacion))
        {
            return Resultado.Fallo<TramiteGuardado>(Duplicado);
        }

        var editado = tramite.Editar(
            entrada.Nombre ?? string.Empty, entrada.Descripcion ?? string.Empty, validada.Valor, entrada.PlazoDiasHabiles, entrada.AreaId,
            entrada.Requisitos, entrada.Ruta);
        if (editado.EsFallo)
        {
            return Resultado.Fallo<TramiteGuardado>(editado.Error!);
        }

        Auditar(CatalogoDeAcciones.TramiteEditado, actorId, tramite.Id, direccionIp);
        return await GuardarAsync(tramite, entrada, actorId, direccionIp, cancelacion);
    }

    public async Task<Resultado<TramiteAdminVista>> ActivarAsync(Guid actorId, Guid id, string? direccionIp, CancellationToken cancelacion)
    {
        var tramite = await repositorio.ObtenerAsync(id, cancelacion);
        if (tramite is null)
        {
            return Resultado.Fallo<TramiteAdminVista>(NoExiste);
        }

        var estabaActivo = tramite.Activo;
        var activado = tramite.Activar(estabaActivo || await TieneHorarioBajoBloqueoAsync(cancelacion));
        if (activado.EsFallo)
        {
            return Resultado.Fallo<TramiteAdminVista>(activado.Error!);
        }

        if (!estabaActivo)
        {
            Auditar(CatalogoDeAcciones.TramiteActivado, actorId, tramite.Id, direccionIp);
            await repositorio.GuardarCambiosAsync(cancelacion);
        }

        return Resultado.Exito(VistaAdmin(tramite, await NombresDeAreasAsync(cancelacion)));
    }

    public async Task<Resultado<TramiteAdminVista>> DesactivarAsync(Guid actorId, Guid id, string? direccionIp, CancellationToken cancelacion)
    {
        var tramite = await repositorio.ObtenerAsync(id, cancelacion);
        if (tramite is null)
        {
            return Resultado.Fallo<TramiteAdminVista>(NoExiste);
        }

        if (tramite.Activo)
        {
            tramite.Desactivar();
            Auditar(CatalogoDeAcciones.TramiteDesactivado, actorId, tramite.Id, direccionIp);
            await repositorio.GuardarCambiosAsync(cancelacion);
        }

        return Resultado.Exito(VistaAdmin(tramite, await NombresDeAreasAsync(cancelacion)));
    }

    public Task<ConfiguracionDeTramites> ObtenerConfiguracionAsync(CancellationToken cancelacion)
        => repositorio.ObtenerConfiguracionAsync(cancelacion);

    public async Task<Resultado<ConfiguracionDeTramites>> ActualizarConfiguracionAsync(
        Guid actorId, ConfiguracionDeTramites configuracion, string? direccionIp, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);

        if (configuracion.PlazoSubsanacionDias is < ConfiguracionDeTramites.PlazoDeSubsanacionMinimo or > ConfiguracionDeTramites.PlazoDeSubsanacionMaximo
            || configuracion.UmbralPorVencerDias is < 0 or > ConfiguracionDeTramites.UmbralMaximo)
        {
            return Resultado.Fallo<ConfiguracionDeTramites>(ConfiguracionInvalida);
        }

        repositorio.GuardarConfiguracion(configuracion);
        await repositorio.GuardarCambiosAsync(cancelacion);
        return Resultado.Exito(configuracion);
    }

    // ---------- apoyo ----------

    /// <summary>Costo en <c>Dinero</c> y áreas activas del trámite y de cada paso (comprobaciones que no son del dominio puro).</summary>
    private async Task<Resultado<Dinero>> ValidarEntradaAsync(EntradaDeTramite entrada, CancellationToken cancelacion)
    {
        if (!decimal.TryParse(entrada.Costo, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var monto))
        {
            return Resultado.Fallo<Dinero>(CostoInvalido);
        }

        var costo = Dinero.Crear(monto);
        if (costo.EsFallo)
        {
            return costo;
        }

        var activas = (await repositorio.AreasAsync(cancelacion)).Where(a => a.Activa).Select(a => a.Id).ToHashSet();
        var areas = (entrada.Ruta ?? []).Select(p => p.AreaId).Append(entrada.AreaId).Where(id => id != Guid.Empty);
        return areas.Any(id => !activas.Contains(id)) ? Resultado.Fallo<Dinero>(AreaInvalida) : costo;
    }

    private async Task<Resultado<TramiteGuardado>> GuardarAsync(
        Tramite tramite, EntradaDeTramite entrada, Guid actorId, string? direccionIp, CancellationToken cancelacion)
    {
        var advertencias = DetectorDeMencionDeDni.Revisar(entrada.Requisitos);
        if (advertencias.Count > 0)
        {
            Auditar(CatalogoDeAcciones.TramiteAdvertenciaDni, actorId, tramite.Id, direccionIp);
        }

        await repositorio.GuardarCambiosAsync(cancelacion);
        return Resultado.Exito(new TramiteGuardado(VistaAdmin(tramite, await NombresDeAreasAsync(cancelacion)), advertencias));
    }

    /// <summary>Toma el bloqueo del horario y lo lee de la base: quien vacía el horario toma el mismo bloqueo (FR-264, R-215).</summary>
    private async Task<bool> TieneHorarioBajoBloqueoAsync(CancellationToken cancelacion)
    {
        await repositorio.BloquearHorarioAsync(cancelacion);
        return await repositorio.InstitucionTieneHorarioAsync(cancelacion);
    }

    private async Task<IReadOnlyDictionary<Guid, string>> NombresDeAreasAsync(CancellationToken cancelacion)
        => (await repositorio.AreasAsync(cancelacion)).ToDictionary(a => a.Id, a => a.Nombre);

    private void Auditar(string accion, Guid actorId, Guid tramiteId, string? direccionIp)
        => auditoria.Registrar(new SolicitudDeAuditoria(accion, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = actorId,
            ActorRol = Roles.AdministradorDeInstitucion,
            EntidadTipo = EntidadTipo,
            EntidadId = tramiteId,
            DireccionIp = direccionIp,
        });

    private static string NombreDelArea(IReadOnlyDictionary<Guid, string> areas, Guid id) => areas.TryGetValue(id, out var nombre) ? nombre : string.Empty;

    private static RequisitoVista VistaDeRequisito(Requisito r) => new(r.Id, r.Texto, r.Obligatorio, r.Modalidad, r.NombreDocumento, r.Condicion);

    // FR-202 y FR-205 (enmienda 7): los requisitos y los pasos salen en el orden que definió la institución. EF Core no garantiza el
    // orden de una colección incluida, así que se ordena siempre por su Orden y no se confía en el de la colección.
    private static IEnumerable<RequisitoVista> RequisitosEnOrden(Tramite t) => t.Requisitos.OrderBy(r => r.Orden).Select(VistaDeRequisito);

    private static TramitePublicoVista VistaPublica(Tramite t, IReadOnlyDictionary<Guid, string> areas)
        => new(t.Id, t.Nombre, t.Descripcion, t.Costo.ToString(), t.PlazoDiasHabiles, NombreDelArea(areas, t.AreaId), [.. RequisitosEnOrden(t)]);

    private static TramiteAdminVista VistaAdmin(Tramite t, IReadOnlyDictionary<Guid, string> areas)
        => new(
            t.Id, t.Nombre, t.Descripcion, t.Costo.ToString(), t.PlazoDiasHabiles, t.AreaId, NombreDelArea(areas, t.AreaId), t.Activo, t.Version,
            [.. RequisitosEnOrden(t)],
            [.. t.Ruta.OrderBy(p => p.Orden).Select(p => new PasoVista(p.AreaId, NombreDelArea(areas, p.AreaId), p.Accion))]);
}
