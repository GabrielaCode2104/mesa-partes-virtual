using MesaPartes.Application.Administracion;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Constancias;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Presentacion;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Presentacion;

/// <summary>Repositorio de la presentación en memoria (T240): simula el contador, la clave de solicitud única y la transacción.</summary>
internal sealed class RepositorioDePresentacionFalso : IRepositorioDePresentacion
{
    private readonly List<Tramite> _tramites = [];
    private readonly Dictionary<Guid, SolicitanteDePresentacion> _solicitantes = [];
    private readonly List<(Expediente Expediente, Constancia Constancia)> _presentaciones = [];
    private (ExpedientePresentado Presentado, BeneficiarioDeExpediente Beneficiario, Constancia Constancia)? _pendiente;
    private BorradorDePresentacion? _borradorPorQuitar;
    private int _ultimo;

    public bool InstitucionActiva { get; set; } = true;

    /// <summary>Simula que otra solicitud con la misma clave se confirmó justo antes (carrera del doble clic).</summary>
    public (Expediente Expediente, Constancia Constancia)? GanadorDeLaCarrera { get; set; }

    public List<BorradorDePresentacion> Borradores { get; } = [];

    public List<Adjunto> Adjuntos { get; } = [];

    public List<BeneficiarioDeExpediente> Beneficiarios { get; } = [];

    public IReadOnlyList<(Expediente Expediente, Constancia Constancia)> Presentaciones => _presentaciones;

    public int NumerosTomados { get; private set; }

    public int Guardados { get; private set; }

    public void Agregar(Tramite tramite) => _tramites.Add(tramite);

    public void Agregar(SolicitanteDePresentacion solicitante) => _solicitantes[solicitante.Id] = solicitante;

    public Task<SolicitanteDePresentacion?> SolicitanteAsync(Guid id, CancellationToken cancelacion)
        => Task.FromResult(_solicitantes.GetValueOrDefault(id));

    public Task<bool> InstitucionActivaAsync(CancellationToken cancelacion) => Task.FromResult(InstitucionActiva);

    public Task<string> NombreDeInstitucionAsync(CancellationToken cancelacion) => Task.FromResult("Colegio de Prueba");

    public Task<Tramite?> TramiteAsync(Guid id, CancellationToken cancelacion) => Task.FromResult(_tramites.FirstOrDefault(t => t.Id == id));

    public Task<string> NombreDeAreaAsync(Guid areaId, CancellationToken cancelacion) => Task.FromResult("Secretaría");

    public Task<BorradorDePresentacion?> BorradorAsync(Guid id, CancellationToken cancelacion)
        => Task.FromResult(Borradores.FirstOrDefault(b => b.Id == id));

    public Task<IReadOnlyList<Adjunto>> AdjuntosDelBorradorAsync(Guid borradorId, CancellationToken cancelacion)
        => Task.FromResult<IReadOnlyList<Adjunto>>([.. Adjuntos.Where(a => a.BorradorId == borradorId).OrderBy(a => a.SubidoEn)]);

    public void Agregar(BorradorDePresentacion borrador) => Borradores.Add(borrador);

    public void Agregar(Adjunto adjunto) => Adjuntos.Add(adjunto);

    public void Quitar(Adjunto adjunto) => Adjuntos.Remove(adjunto);

    /// <summary>Dentro de una presentación, el borrador se elimina solo si la transacción se confirma.</summary>
    public void Quitar(BorradorDePresentacion borrador)
    {
        if (_pendiente is null)
        {
            Borradores.Remove(borrador);
        }
        else
        {
            _borradorPorQuitar = borrador;
        }
    }

    public Task GuardarCambiosAsync(CancellationToken cancelacion)
    {
        Guardados++;
        return Task.CompletedTask;
    }

    public Task<PresentacionExistente?> PresentadoConClaveAsync(Guid solicitanteId, Guid claveSolicitud, CancellationToken cancelacion)
    {
        var encontrada = _presentaciones.FirstOrDefault(p => p.Expediente.SolicitanteId == solicitanteId && p.Expediente.ClaveSolicitud == claveSolicitud);
        return Task.FromResult(encontrada.Expediente is null ? null : new PresentacionExistente(encontrada.Expediente, encontrada.Constancia.Id));
    }

    public Task<Expediente?> PresentadoDesdeBorradorAsync(Guid solicitanteId, Guid borradorId, CancellationToken cancelacion)
        => Task.FromResult(_presentaciones.Select(p => p.Expediente)
            .FirstOrDefault(e => e.SolicitanteId == solicitanteId && e.BorradorOrigenId == borradorId));

    public Task<NumeroDeExpediente> IniciarPresentacionAsync(DateTimeOffset ahora, CancellationToken cancelacion)
    {
        NumerosTomados++;
        return Task.FromResult(NumeroDeExpediente.Crear(NumeroDeExpediente.AnioEnLima(ahora), _ultimo + 1));
    }

    public void AgregarPresentacion(ExpedientePresentado presentado, BeneficiarioDeExpediente beneficiario, Constancia constancia)
        => _pendiente = (presentado, beneficiario, constancia);

    public Task<bool> ConfirmarPresentacionAsync(CancellationToken cancelacion)
    {
        var pendiente = _pendiente ?? throw new InvalidOperationException("No hay presentación que confirmar.");
        var borrador = _borradorPorQuitar;
        _pendiente = null;
        _borradorPorQuitar = null;
        if (GanadorDeLaCarrera is { } ganador)
        {
            _presentaciones.Add(ganador); // la otra solicitud ganó: esta se revierte y no consume número
            return Task.FromResult(false);
        }

        if (borrador is not null)
        {
            Borradores.Remove(borrador);
        }

        _ultimo++;
        _presentaciones.Add((pendiente.Presentado.Expediente, pendiente.Constancia));
        Beneficiarios.Add(pendiente.Beneficiario);
        Guardados++;
        return Task.FromResult(true);
    }
}

/// <summary>Almacén de documentos en memoria: guarda el contenido tal como llega (el cifrado es de Infrastructure).</summary>
internal sealed class AlmacenDeDocumentosFalso : IAlmacenDeDocumentos
{
    public Dictionary<string, byte[]> Objetos { get; } = [];

    public Task GuardarAsync(Guid institucionId, Guid adjuntoId, string claveObjeto, ReadOnlyMemory<byte> contenido, CancellationToken cancelacion)
    {
        Objetos[claveObjeto] = contenido.ToArray();
        return Task.CompletedTask;
    }

    public Task<byte[]?> LeerAsync(Guid institucionId, Guid adjuntoId, string claveObjeto, CancellationToken cancelacion)
        => Task.FromResult(Objetos.GetValueOrDefault(claveObjeto));

    public Task EliminarAsync(string claveObjeto, CancellationToken cancelacion)
    {
        Objetos.Remove(claveObjeto);
        return Task.CompletedTask;
    }
}

internal sealed class GeneradorDeCodigosFalso : IGeneradorDeCodigosDeConstancia
{
    public string Generar() => "ABCD1234EFGH";
}

internal sealed class CalendarioFalso : ICalendarioInstitucional
{
    public CalendarioDeLaInstitucion Calendario { get; set; } = new(
        HorarioDeAtencion.Crear([.. Enumerable.Range(1, 5).Select(d => new TramoDeAtencion(d, new TimeOnly(8, 0), new TimeOnly(17, 0)))]).Valor,
        new HashSet<DateOnly>());

    public Task<CalendarioDeLaInstitucion> ObtenerAsync(CancellationToken cancelacion) => Task.FromResult(Calendario);
}

internal sealed class BandejaFalsa : IBandejaDeSalida
{
    public List<(CanalDeMensaje Canal, string Plantilla, string Destinatario, IReadOnlyDictionary<string, string> Parametros)> Mensajes { get; } = [];

    public int Publicaciones { get; private set; }

    /// <summary>Identificador de cada mensaje encolado, en el mismo orden que <see cref="Mensajes"/> (T441).</summary>
    public List<Guid> Ids { get; } = [];

    public Guid Encolar(CanalDeMensaje canal, string plantilla, string destinatario, IReadOnlyDictionary<string, string> parametros)
    {
        Mensajes.Add((canal, plantilla, destinatario, parametros));
        var id = Guid.CreateVersion7();
        Ids.Add(id);
        return id;
    }

    public Task PublicarPendientesAsync(CancellationToken cancelacion = default)
    {
        Publicaciones++;
        return Task.CompletedTask;
    }
}

internal sealed class AuditoriaDePresentacionFalsa : IRegistroDeAuditoria
{
    public List<SolicitudDeAuditoria> Eventos { get; } = [];

    public void Registrar(SolicitudDeAuditoria solicitud) => Eventos.Add(solicitud);
}

internal sealed class ContextoDePresentacionFalso(Guid institucionId) : IContextoDeInstitucion
{
    public bool EstaFijado => true;

    public bool EsPlataforma => false;

    public Guid InstitucionId { get; } = institucionId;
}

internal sealed class RelojDePresentacion(DateTimeOffset ahora) : IReloj
{
    public DateTimeOffset AhoraUtc { get; set; } = ahora;
}
