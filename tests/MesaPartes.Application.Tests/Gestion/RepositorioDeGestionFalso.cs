using MesaPartes.Application.Gestion;
using MesaPartes.Application.Notificaciones;
using MesaPartes.Application.Presentacion;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Firmas;
using MesaPartes.Domain.Notificaciones;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Tests.Gestion;

/// <summary>
/// Repositorio de gestión en memoria (T280). Guarda lo agregado solo al llamar a <see cref="GuardarCambiosAsync"/>; con
/// <see cref="OtraSolicitudGanaLaCarrera"/> el guardado responde falso y descarta la unidad de trabajo, como el control optimista
/// por versión de Infrastructure.
/// </summary>
internal sealed class RepositorioDeGestionFalso : IRepositorioDeGestion
{
    private readonly List<object> _porGuardar = [];

    public Dictionary<(Guid Usuario, string Rol), ActorDeGestion> Actores { get; } = [];

    public Dictionary<Guid, ExpedienteParaGestion> Expedientes { get; } = [];

    public List<Movimiento> Movimientos { get; } = [];

    public List<VerificacionDeRequisito> Verificaciones { get; } = [];

    public List<Observacion> Observaciones { get; } = [];

    public List<Adjunto> Adjuntos { get; } = [];

    /// <summary>Notificaciones depositadas (T406); las pruebas de subsanación la comparten con el repositorio de expedientes.</summary>
    public List<NotificacionDeCasilla> Notificaciones { get; } = [];

    /// <summary>Constancias emitidas (T406); las pruebas de subsanación la comparten con el repositorio de expedientes.</summary>
    public List<Constancia> Constancias { get; } = [];

    public int PlazoSubsanacionDias { get; set; } = 2;

    public bool OtraSolicitudGanaLaCarrera { get; set; }

    public int Guardados { get; private set; }

    public FiltroDeBandeja? UltimoFiltro { get; private set; }

    public int? UltimaPagina { get; private set; }

    /// <summary>Las áreas activas que devuelve <see cref="AreasActivasAsync"/> (T392).</summary>
    public List<AreaDeGestionVista> Areas { get; } = [];

    public int AreasConsultadas { get; private set; }

    public Task<IReadOnlyList<AreaDeGestionVista>> AreasActivasAsync(CancellationToken cancelacion)
    {
        AreasConsultadas++;
        return Task.FromResult<IReadOnlyList<AreaDeGestionVista>>([.. Areas]);
    }

    /// <summary>Como Infrastructure: las áreas de los responsables de área y directores registrados (enmienda 19, FR-293).</summary>
    public Task<IReadOnlySet<Guid>> AreasAtendidasAsync(CancellationToken cancelacion)
        => Task.FromResult<IReadOnlySet<Guid>>(Actores.Values
            .Where(a => a.Rol is Roles.ResponsableDeArea or Roles.Director && a.AreaId is not null)
            .Select(a => a.AreaId!.Value)
            .ToHashSet());

    public void Agregar(ActorDeGestion actor) => Actores[(actor.Id, actor.Rol)] = actor;

    public void Agregar(ExpedienteParaGestion expediente) => Expedientes[expediente.Expediente.Id] = expediente;

    public Task<ActorDeGestion?> ActorAsync(Guid usuarioId, string rol, CancellationToken cancelacion)
        => Task.FromResult(Actores.GetValueOrDefault((usuarioId, rol)));

    public Task<ExpedienteParaGestion?> ExpedienteAsync(Guid expedienteId, CancellationToken cancelacion)
        => Task.FromResult(Expedientes.GetValueOrDefault(expedienteId));

    public Task<IReadOnlyList<Movimiento>> HojaDeRutaAsync(Guid expedienteId, CancellationToken cancelacion)
        => Task.FromResult<IReadOnlyList<Movimiento>>([.. Movimientos.Where(m => m.ExpedienteId == expedienteId).OrderBy(m => m.Secuencia)]);

    public Task<IReadOnlyList<Observacion>> ObservacionesAsync(Guid expedienteId, CancellationToken cancelacion)
        => Task.FromResult<IReadOnlyList<Observacion>>([.. Observaciones.Where(o => o.ExpedienteId == expedienteId).OrderBy(o => o.ObservadaEn)]);

    public Task<Observacion?> ObservacionPendienteAsync(Guid expedienteId, CancellationToken cancelacion)
        => Task.FromResult(Observaciones.LastOrDefault(o => o.ExpedienteId == expedienteId && o.Estado == EstadoDeObservacion.Pendiente));

    public Task<bool> TieneDocumentoDeRespuestaAsync(Guid expedienteId, CancellationToken cancelacion)
        => Task.FromResult(Adjuntos.Any(a => a.ExpedienteId == expedienteId && a.Rol == RolDeAdjunto.Respuesta));

    public Task<CupoDeAdjuntos> CupoDelExpedienteAsync(Guid expedienteId, CancellationToken cancelacion)
    {
        var delExpediente = Adjuntos.Where(a => a.ExpedienteId == expedienteId).ToList();
        return Task.FromResult(new CupoDeAdjuntos(delExpediente.Count, delExpediente.Sum(a => a.TamanoBytes)));
    }

    /// <summary>Nombre, cargo y área de quien actúa, por persona; sin entrada, los de una responsable de área (T495).</summary>
    public Dictionary<Guid, IdentidadDelPersonal> Identidades { get; } = [];

    public Task<IdentidadDelPersonal> IdentidadAsync(Guid usuarioId, string rol, Guid? areaId, CancellationToken cancelacion)
        => Task.FromResult(Identidades.GetValueOrDefault(
            usuarioId,
            new IdentidadDelPersonal("Rosa Pérez", rol == Roles.Director ? "Director" : "Responsable de área", "Secretaría académica")));

    public Task<CupoDeAdjuntos> CupoDeInternosAsync(Guid expedienteId, CancellationToken cancelacion)
    {
        var internos = Adjuntos.Where(a => a.ExpedienteId == expedienteId && a.Rol == RolDeAdjunto.Interno).ToList();
        return Task.FromResult(new CupoDeAdjuntos(internos.Count, internos.Sum(a => a.TamanoBytes)));
    }

    public Task<IReadOnlyList<Adjunto>> AdjuntosDelExpedienteAsync(Guid expedienteId, IReadOnlyCollection<Guid> adjuntoIds, CancellationToken cancelacion)
        => Task.FromResult<IReadOnlyList<Adjunto>>([.. Adjuntos.Where(a => a.ExpedienteId == expedienteId && adjuntoIds.Contains(a.Id))]);

    public Task<int> SiguienteSecuenciaAsync(Guid expedienteId, CancellationToken cancelacion)
        => Task.FromResult(Movimientos.Where(m => m.ExpedienteId == expedienteId).Select(m => m.Secuencia).DefaultIfEmpty(0).Max() + 1);

    public Task<int> PlazoSubsanacionDiasAsync(CancellationToken cancelacion) => Task.FromResult(PlazoSubsanacionDias);

    public void Agregar(Movimiento movimiento) => _porGuardar.Add(movimiento);

    public void Agregar(VerificacionDeRequisito verificacion) => _porGuardar.Add(verificacion);

    public void Agregar(Observacion observacion) => _porGuardar.Add(observacion);

    public void Agregar(Adjunto adjunto) => _porGuardar.Add(adjunto);

    public void Agregar(NotificacionDeCasilla notificacion) => _porGuardar.Add(notificacion);

    public void Agregar(Constancia constancia) => _porGuardar.Add(constancia);

    /// <summary>Firmas guardadas (T296), de solo inserción.</summary>
    public List<Firma> Firmas { get; } = [];

    /// <summary>Nombre y rol con que figura quien firmó, como lo arma Infrastructure.</summary>
    public string Firmante { get; set; } = "Jorge Palomino Ccori · Director";

    public void Agregar(Firma firma) => _porGuardar.Add(firma);

    /// <summary>Como Infrastructure: el último documento de respuesta agregado al expediente.</summary>
    public Task<Adjunto?> DocumentoDeRespuestaVigenteAsync(Guid expedienteId, CancellationToken cancelacion)
        => Task.FromResult(Adjuntos.LastOrDefault(a => a.ExpedienteId == expedienteId && a.Rol == RolDeAdjunto.Respuesta));

    /// <summary>Nombre de la institución de las pruebas (T516).</summary>
    public string NombreDeLaInstitucion { get; set; } = "I.E. de Prueba";

    public Task<string> NombreDeLaInstitucionAsync(CancellationToken cancelacion) => Task.FromResult(NombreDeLaInstitucion);

    public Task<FirmaVigente?> FirmaVigenteAsync(Guid expedienteId, CancellationToken cancelacion)
    {
        var firma = Firmas.LastOrDefault(f => f.ExpedienteId == expedienteId);
        return Task.FromResult(firma is null ? null : new FirmaVigente(firma, Firmante, Adjuntos.Single(a => a.Id == firma.AdjuntoId)));
    }

    public Task<DateTimeOffset?> SurteEfectoDeLaObservacionAsync(Guid observacionId, CancellationToken cancelacion)
        => Task.FromResult(Notificaciones.FirstOrDefault(n => n.ObservacionId == observacionId)?.SurteEfectoEn);

    /// <summary>Estado de los mensajes de la bandeja de salida por identificador (T441); sin entrada, pendiente y sin intentos.</summary>
    public Dictionary<Guid, EstadoDeMensaje> EstadosDeMensajes { get; } = [];

    /// <summary>Como Infrastructure: la notificación de respuesta, su constancia y el estado de sus mensajes (T441).</summary>
    public Task<NotificacionDeRespuesta?> NotificacionDeRespuestaAsync(Guid expedienteId, CancellationToken cancelacion)
    {
        var notificacion = Notificaciones.SingleOrDefault(n => n.ExpedienteId == expedienteId && n.Tipo == TipoDeNotificacion.Respuesta);
        if (notificacion is null)
        {
            return Task.FromResult<NotificacionDeRespuesta?>(null);
        }

        EstadoDeMensaje? Estado(Guid? id) => id is { } mensaje ? EstadosDeMensajes.GetValueOrDefault(mensaje, new EstadoDeMensaje("pendiente", 0)) : null;
        return Task.FromResult<NotificacionDeRespuesta?>(new NotificacionDeRespuesta(
            notificacion, Constancias.Single(c => c.ReferenciaId == notificacion.Id), Estado(notificacion.MensajeCorreoId),
            Estado(notificacion.MensajeSmsId)));
    }

    public Task<bool> GuardarCambiosAsync(CancellationToken cancelacion)
    {
        Guardados++;
        if (OtraSolicitudGanaLaCarrera)
        {
            OtraSolicitudGanaLaCarrera = false;
            _porGuardar.Clear();
            return Task.FromResult(false);
        }

        Movimientos.AddRange(_porGuardar.OfType<Movimiento>());
        Verificaciones.AddRange(_porGuardar.OfType<VerificacionDeRequisito>());
        Observaciones.AddRange(_porGuardar.OfType<Observacion>());
        Adjuntos.AddRange(_porGuardar.OfType<Adjunto>());
        Notificaciones.AddRange(_porGuardar.OfType<NotificacionDeCasilla>());
        Constancias.AddRange(_porGuardar.OfType<Constancia>());
        Firmas.AddRange(_porGuardar.OfType<Firma>());
        _porGuardar.Clear();
        return Task.FromResult(true);
    }

    public Task<BandejaVista> BandejaAsync(FiltroDeBandeja filtro, int pagina, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        UltimoFiltro = filtro;
        UltimaPagina = pagina;
        var elementos = Expedientes.Values
            .Where(e => filtro.Estados.Contains(e.Expediente.Estado) && (filtro.AreaId is null || e.Expediente.AreaActualId == filtro.AreaId))
            .Select(e => new ElementoDeBandejaVista(
                e.Expediente.Id, e.Expediente.NumeroVisible, e.Expediente.TramiteCongelado.Nombre, e.Expediente.Estado, e.Expediente.PresentadoEn,
                e.Expediente.VenceEn, null, false, false, false, null, null, e.Expediente.Version))
            .ToList();
        return Task.FromResult(new BandejaVista(elementos, elementos.Count, pagina, null));
    }

    public Task<ExpedienteDeGestionVista?> VistaAsync(Guid expedienteId, CancellationToken cancelacion)
    {
        if (!Expedientes.TryGetValue(expedienteId, out var datos))
        {
            return Task.FromResult<ExpedienteDeGestionVista?>(null);
        }

        var e = datos.Expediente;
        return Task.FromResult<ExpedienteDeGestionVista?>(new ExpedienteDeGestionVista(
            e.Id, e.NumeroVisible, e.TramiteCongelado.Nombre, e.Estado, e.Version,
            new PersonaDeGestionVista("Rosa", "4•••••78"),
            new BeneficiarioDeGestionVista("Rosa", "4•••••78", "estudiante", "5.º de secundaria", datos.Relacion),
            e.PresentadoEn, e.VenceEn, e.PlazoSuspendido, e.DiasRestantesSuspension,
            [], [],
            // Como Infrastructure: toda la hoja de ruta y todos los adjuntos del expediente, sin filtrar (T399).
            [.. Movimientos.Where(m => m.ExpedienteId == expedienteId).OrderBy(m => m.Secuencia).Select(m => new MovimientoDeGestionVista(
                m.Secuencia, m.Accion, m.OcurridoEn, "Sistema", null, null, m.EstadoAnterior, m.EstadoNuevo ?? e.Estado, m.Comentario, m.EsDesvio))],
            [.. Adjuntos.Where(a => a.ExpedienteId == expedienteId).OrderBy(a => a.SubidoEn).Select(a => new AdjuntoVista(
                a.Id, a.Rol, a.RequisitoId, a.NombreOriginalEnClaro ?? string.Empty, a.TipoContenido, a.TamanoBytes, a.Sha256, a.SubidoEn))],
            []));
    }
}
