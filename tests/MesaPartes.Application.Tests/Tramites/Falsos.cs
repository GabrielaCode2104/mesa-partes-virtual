using MesaPartes.Application.Administracion;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Puertos;
using MesaPartes.Application.Tramites;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Tramites;

/// <summary>Apoyo de las pruebas unitarias de los casos de uso de trámites (T219): puertos en memoria.</summary>
internal sealed class RepositorioFalso : IRepositorioDeTramites
{
    private readonly List<Tramite> _tramites = [];
    private readonly Dictionary<Guid, (string Nombre, bool Activa)> _areas = [];

    public string Tipo { get; set; } = "publica";

    /// <summary>Horario de la institución: lo que el repositorio lee «de la base» al activar un trámite.</summary>
    public HorarioFalso Horario { get; set; } = HorarioFalso.ConHorario();

    public int Bloqueos { get; private set; }

    public ConfiguracionDeTramites Configuracion { get; set; } = ConfiguracionDeTramites.PorDefecto;

    public int Guardados { get; private set; }

    public List<string> AreasCreadas { get; } = [];

    public IReadOnlyList<Tramite> Tramites => _tramites;

    public Guid AgregarArea(string nombre, bool activa = true)
    {
        var id = Guid.CreateVersion7();
        _areas[id] = (nombre, activa);
        return id;
    }

    public void Agregar(Tramite tramite) => _tramites.Add(tramite);

    public Task<Tramite?> ObtenerAsync(Guid id, CancellationToken cancelacion) => Task.FromResult(_tramites.FirstOrDefault(t => t.Id == id));

    public Task<IReadOnlyList<Tramite>> ListarAsync(bool soloActivos, CancellationToken cancelacion)
        => Task.FromResult<IReadOnlyList<Tramite>>([.. _tramites.Where(t => !soloActivos || t.Activo).OrderBy(t => t.Nombre, StringComparer.OrdinalIgnoreCase)]);

    public Task<bool> NombreEnUsoAsync(string nombre, Guid? exceptoId, CancellationToken cancelacion)
        => Task.FromResult(_tramites.Any(t => t.Id != exceptoId && string.Equals(t.Nombre, nombre, StringComparison.OrdinalIgnoreCase)));

    public Task<IReadOnlyList<AreaDeTramite>> AreasAsync(CancellationToken cancelacion)
        => Task.FromResult<IReadOnlyList<AreaDeTramite>>([.. _areas.Select(a => new AreaDeTramite(a.Key, a.Value.Nombre, a.Value.Activa))]);

    public Task<Guid> ObtenerOCrearAreaAsync(string nombre, CancellationToken cancelacion)
    {
        var existente = _areas.FirstOrDefault(a => string.Equals(a.Value.Nombre, nombre, StringComparison.OrdinalIgnoreCase));
        if (existente.Key != Guid.Empty)
        {
            return Task.FromResult(existente.Key);
        }

        AreasCreadas.Add(nombre);
        return Task.FromResult(AgregarArea(nombre));
    }

    public Task BloquearHorarioAsync(CancellationToken cancelacion)
    {
        Bloqueos++;
        return Task.CompletedTask;
    }

    public Task<bool> InstitucionTieneHorarioAsync(CancellationToken cancelacion) => Task.FromResult(Horario.Tramos.Count > 0);

    public Task<string> TipoDeInstitucionAsync(CancellationToken cancelacion) => Task.FromResult(Tipo);

    public Task<ConfiguracionDeTramites> ObtenerConfiguracionAsync(CancellationToken cancelacion) => Task.FromResult(Configuracion);

    public void GuardarConfiguracion(ConfiguracionDeTramites configuracion) => Configuracion = configuracion;

    public Task GuardarCambiosAsync(CancellationToken cancelacion)
    {
        Guardados++;
        return Task.CompletedTask;
    }
}

internal sealed class AuditoriaFalsa : IRegistroDeAuditoria
{
    public List<SolicitudDeAuditoria> Eventos { get; } = [];

    public void Registrar(SolicitudDeAuditoria solicitud) => Eventos.Add(solicitud);
}

internal sealed class ContextoFalso(Guid institucionId) : IContextoDeInstitucion
{
    public bool EstaFijado => true;

    public bool EsPlataforma => false;

    public Guid InstitucionId { get; } = institucionId;
}

/// <summary>Servicio de horario en memoria: el horario que se guarda es el que lee el repositorio falso.</summary>
internal sealed class HorarioFalso : IHorarioDeAtencion
{
    private IReadOnlyList<TramoDeAtencion> _tramos = [];

    public int Reemplazos { get; private set; }

    public IReadOnlyList<TramoDeAtencion> Tramos => _tramos;

    public static HorarioFalso ConHorario()
    {
        var horario = new HorarioFalso();
        horario._tramos = [new TramoDeAtencion(1, new TimeOnly(8, 0), new TimeOnly(13, 0))];
        return horario;
    }

    /// <summary>Deja a la institución sin horario (para probar el rechazo de la activación).</summary>
    public void Vaciar() => _tramos = [];

    Task<IReadOnlyList<TramoDeAtencion>> IHorarioDeAtencion.ObtenerAsync(CancellationToken cancelacion) => Task.FromResult(_tramos);

    public Task<Resultado<IReadOnlyList<TramoDeAtencion>>> ReemplazarAsync(
        Guid actorId, IReadOnlyList<TramoDeAtencion> tramos, string? direccionIp, CancellationToken cancelacion)
    {
        _tramos = tramos;
        Reemplazos++;
        return Task.FromResult(Resultado.Exito(tramos));
    }
}
