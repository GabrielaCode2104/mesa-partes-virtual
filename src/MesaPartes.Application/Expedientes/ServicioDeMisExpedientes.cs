using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Pagos;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Notificaciones;
using MesaPartes.Domain.Pagos;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Expedientes;

/// <summary>
/// Mis expedientes, seguimiento, constancias y descarga de documentos (FR-211, FR-214, FR-215, FR-233, FR-244). El administrado ve
/// un resumen en lenguaje simple, sin comentarios internos ni nombres del personal.
/// </summary>
public sealed class ServicioDeMisExpedientes(
    IRepositorioDeExpedientes repositorio,
    IAlmacenDeDocumentos almacen,
    IRegistroDeAuditoria auditoria,
    IContextoDeInstitucion contexto,
    IReloj reloj) : IMisExpedientes
{
    public const int TamanoDePagina = 20;

    private static readonly ErrorDeDominio NoExiste = ErrorDeDominio.NoEncontrado("no_encontrado", "El expediente no existe.");
    private static readonly ErrorDeDominio ConstanciaNoExiste = ErrorDeDominio.NoEncontrado("no_encontrado", "La constancia no existe.");
    private static readonly ErrorDeDominio DocumentoNoExiste = ErrorDeDominio.NoEncontrado("no_encontrado", "El documento no existe.");

    /// <summary>
    /// Roles del personal de gestión que abren los documentos de esta ruta (T485, enmienda 32, R-234). Faltaba el responsable de
    /// área, que recibía <c>no_encontrado</c> al abrir un documento del administrado con el expediente ya tomado. La regla fina
    /// del legajo (FR-308) la aplica la ruta de gestión; esta ruta conserva el acceso de los tres roles de gestión.
    /// </summary>
    private static readonly string[] PersonalConAcceso = [Roles.MesaDePartes, Roles.Director, Roles.ResponsableDeArea];

    public async Task<PaginaDeMisExpedientes> ListarAsync(Guid solicitanteId, int pagina, CancellationToken cancelacion)
    {
        var numeroDePagina = Math.Max(1, pagina);
        var (expedientes, total) = await repositorio.DelSolicitanteAsync(solicitanteId, (numeroDePagina - 1) * TamanoDePagina, TamanoDePagina, cancelacion);
        var ids = expedientes.Select(e => e.Id).ToList();
        var beneficiarios = await repositorio.BeneficiariosAsync(ids, cancelacion);
        var movimientos = await repositorio.UltimosMovimientosAsync(ids, cancelacion);
        var conPagoEnCurso = await repositorio.ConPagoEnCursoAsync(ids, reloj.AhoraUtc, cancelacion);
        return new PaginaDeMisExpedientes([.. expedientes.Select(e => Resumen(e, beneficiarios, movimientos, conPagoEnCurso.Contains(e.Id)))], total);
    }

    public async Task<Resultado<ExpedienteDelAdministradoVista>> ObtenerAsync(Guid solicitanteId, Guid expedienteId, CancellationToken cancelacion)
    {
        var expediente = await DelSolicitanteAsync(solicitanteId, expedienteId, cancelacion);
        if (expediente is null)
        {
            return Resultado.Fallo<ExpedienteDelAdministradoVista>(NoExiste);
        }

        var beneficiarios = await repositorio.BeneficiariosAsync([expediente.Id], cancelacion);
        var movimientos = await repositorio.UltimosMovimientosAsync([expediente.Id], cancelacion);
        var pagoEnCurso = (await repositorio.ConPagoEnCursoAsync([expediente.Id], reloj.AhoraUtc, cancelacion)).Contains(expediente.Id);
        var observacion = expediente.Estado == EstadoDeExpediente.Observado
            ? await repositorio.ObservacionPendienteAsync(expediente.Id, cancelacion)
            : null;
        return Resultado.Exito(new ExpedienteDelAdministradoVista(
            Resumen(expediente, beneficiarios, movimientos, pagoEnCurso), expediente.PresentadoEn, expediente.VenceEn,
            expediente.PlazoSuspendido, expediente.CostoCongelado.ToString(),
            DebePagar: expediente.Estado == EstadoDeExpediente.PendientePago, Avance(expediente, pagoEnCurso),
            observacion is null
                ? null
                : VistaDeObservacion(observacion, expediente.TramiteCongelado, reloj.AhoraUtc,
                    await repositorio.SurteEfectoDeLaObservacionAsync(observacion.Id, cancelacion))));
    }

    /// <summary>
    /// La observación pendiente para el administrado (T288, FR-233): el motivo, los requisitos observados por su texto y el plazo
    /// para subsanar, con <c>vencida</c> si ya pasó, y cuándo surte efecto su notificación en la casilla (enmienda 20, FR-294).
    /// </summary>
    public static ObservacionDelAdministradoVista VistaDeObservacion(
        Observacion observacion, TramiteCongelado tramite, DateTimeOffset ahora, DateTimeOffset? surteEfectoEn = null)
    {
        ArgumentNullException.ThrowIfNull(observacion);
        ArgumentNullException.ThrowIfNull(tramite);
        var observados = RequisitosObservados(observacion, tramite);
        return new ObservacionDelAdministradoVista(
            observacion.Motivo ?? string.Empty, [.. observados.Select(r => r.Texto)], observacion.PlazoSubsanacionHasta,
            observacion.EstadoEn(ahora) == EstadoDeObservacion.Vencida, observados, surteEfectoEn);
    }

    /// <summary>
    /// Cada requisito observado con su clave, su texto y el documento que pide, si pide uno (enmienda 19, FR-292). Una clave que ya
    /// no está en el trámite congelado se omite.
    /// </summary>
    public static IReadOnlyList<RequisitoObservadoVista> RequisitosObservados(Observacion observacion, TramiteCongelado tramite)
    {
        ArgumentNullException.ThrowIfNull(observacion);
        ArgumentNullException.ThrowIfNull(tramite);
        return [.. observacion.RequisitosObservados
            .Select(clave => clave == ClaveDeVerificacion.RelacionEstudiante
                ? new RequisitoObservadoVista(clave, TextoDeLaRelacion, null)
                : tramite.Requisitos.FirstOrDefault(r => r.Id.ToString() == clave) is { } requisito
                    ? new RequisitoObservadoVista(clave, requisito.Texto, requisito.NombreDocumento)
                    : null)
            .OfType<RequisitoObservadoVista>()];
    }

    private const string TextoDeLaRelacion = "Relación con el estudiante verificada con los registros de la institución";

    public async Task<Resultado<IReadOnlyList<ConstanciaVista>>> ConstanciasAsync(Guid solicitanteId, Guid expedienteId, CancellationToken cancelacion)
    {
        var expediente = await DelSolicitanteAsync(solicitanteId, expedienteId, cancelacion);
        if (expediente is null)
        {
            return Resultado.Fallo<IReadOnlyList<ConstanciaVista>>(NoExiste);
        }

        var institucion = await repositorio.NombreDeInstitucionAsync(cancelacion);
        var constancias = await repositorio.ConstanciasAsync(expediente.Id, cancelacion);
        var pagos = await PagosDeAsync(constancias, cancelacion);
        var notificaciones = await NotificacionesDeAsync(constancias, cancelacion);
        return Resultado.Exito<IReadOnlyList<ConstanciaVista>>(
            [.. constancias.OrderBy(c => c.EmitidaEn).Select(c => Vista(c, expediente, institucion, pagos, notificaciones))]);
    }

    public async Task<Resultado<ConstanciaVista>> ConstanciaAsync(Guid solicitanteId, Guid constanciaId, CancellationToken cancelacion)
    {
        var constancia = await repositorio.ConstanciaAsync(constanciaId, cancelacion);
        var expediente = constancia is null ? null : await DelSolicitanteAsync(solicitanteId, constancia.ExpedienteId, cancelacion);
        if (constancia is null || expediente is null)
        {
            return Resultado.Fallo<ConstanciaVista>(ConstanciaNoExiste);
        }

        var pagos = await PagosDeAsync([constancia], cancelacion);
        var notificaciones = await NotificacionesDeAsync([constancia], cancelacion);
        return Resultado.Exito(Vista(constancia, expediente, await repositorio.NombreDeInstitucionAsync(cancelacion), pagos, notificaciones));
    }

    public async Task<IReadOnlyList<ConstanciaVista>> MisConstanciasAsync(Guid solicitanteId, CancellationToken cancelacion)
    {
        var constancias = await repositorio.ConstanciasDelSolicitanteAsync(solicitanteId, cancelacion);
        if (constancias.Count == 0)
        {
            return [];
        }

        var institucion = await repositorio.NombreDeInstitucionAsync(cancelacion);
        var pagos = await PagosDeAsync([.. constancias.Select(c => c.Constancia)], cancelacion);
        var notificaciones = await NotificacionesDeAsync([.. constancias.Select(c => c.Constancia)], cancelacion);
        return [.. constancias
            .OrderByDescending(c => c.Constancia.EmitidaEn).ThenByDescending(c => c.Constancia.Id)
            .Select(c => Vista(c.Constancia, c.Expediente, institucion, pagos, notificaciones))];
    }

    public async Task<Resultado<DocumentoDescargado>> DescargarAdjuntoAsync(
        Guid usuarioId, IReadOnlyCollection<string> roles, Guid expedienteId, Guid adjuntoId, string? direccionIp, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(roles);
        var expediente = await repositorio.ExpedienteAsync(expedienteId, cancelacion);
        var rolDelPersonal = PersonalConAcceso.FirstOrDefault(roles.Contains);
        var puede = expediente is not null && (expediente.SolicitanteId == usuarioId || rolDelPersonal is not null);
        var adjunto = puede ? await repositorio.AdjuntoAsync(expedienteId, adjuntoId, cancelacion) : null;

        // Enmienda 32 (FR-309): los documentos internos de las oficinas viajan con el expediente y no se entregan al administrado.
        if (adjunto is { Rol: Domain.Documentos.RolDeAdjunto.Interno } && rolDelPersonal is null)
        {
            adjunto = null;
        }

        // Enmienda 23 (FR-248): el titular recibe el documento de la respuesta al notificarse, y solo el que se le notificó.
        if (adjunto is { Rol: Domain.Documentos.RolDeAdjunto.Respuesta } && rolDelPersonal is null
            && await repositorio.DocumentoNotificadoAsync(expedienteId, cancelacion) != adjunto.Id)
        {
            adjunto = null;
        }

        var contenido = adjunto is null ? null : await almacen.LeerAsync(contexto.InstitucionId, adjunto.Id, adjunto.ClaveObjeto, cancelacion);

        // T497 (FR-316): el titular recibe el entregable con la hoja de firma y no el original; el personal sigue viendo el original.
        // Una respuesta notificada antes de T496 no tiene entregable y se entrega como estaba.
        if (adjunto is { Rol: Domain.Documentos.RolDeAdjunto.Respuesta } && rolDelPersonal is null && contenido is not null
            && await repositorio.EntregableNotificadoAsync(expedienteId, cancelacion) is { } entregable)
        {
            contenido = await almacen.LeerAsync(contexto.InstitucionId, entregable.NotificacionId, entregable.ClaveObjeto, cancelacion);
        }

        if (adjunto is null || contenido is null)
        {
            return Resultado.Fallo<DocumentoDescargado>(DocumentoNoExiste);
        }

        auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.AdjuntoDescargado, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = usuarioId,
            ActorRol = expediente!.SolicitanteId == usuarioId ? Roles.Administrado : rolDelPersonal,
            EntidadTipo = "adjunto",
            EntidadId = adjunto.Id,
            DireccionIp = direccionIp,
        });
        await repositorio.GuardarCambiosAsync(cancelacion);
        return Resultado.Exito(new DocumentoDescargado(contenido, TipoDeContenido(adjunto.TipoContenido), adjunto.NombreOriginalEnClaro ?? "documento"));
    }

    // ---------- apoyo ----------

    private async Task<Expediente?> DelSolicitanteAsync(Guid solicitanteId, Guid expedienteId, CancellationToken cancelacion)
    {
        var expediente = await repositorio.ExpedienteAsync(expedienteId, cancelacion);
        return expediente?.SolicitanteId == solicitanteId ? expediente : null;
    }

    private static ExpedienteResumenVista Resumen(
        Expediente e, IReadOnlyDictionary<Guid, BeneficiarioDeExpediente> beneficiarios, IReadOnlyDictionary<Guid, DateTimeOffset> movimientos,
        bool pagoEnCurso)
    {
        var beneficiario = beneficiarios.GetValueOrDefault(e.Id);
        var paraOtro = beneficiario is not null && beneficiario.Relacion != RelacionConElBeneficiario.Propio ? beneficiario.NombresEnClaro : null;
        return new ExpedienteResumenVista(
            e.Id, e.NumeroVisible, e.TramiteCongelado.Nombre, e.Estado, paraOtro, Nota(e.Estado),
            movimientos.TryGetValue(e.Id, out var ultimo) ? ultimo : e.PresentadoEn, pagoEnCurso);
    }

    /// <summary>Resumen del estado en lenguaje simple (FR-215); el de pendiente de pago, el de la enmienda 9 (FR-278).</summary>
    public static string Nota(string estado) => estado switch
    {
        EstadoDeExpediente.PendientePago => "Falta pagar el trámite para que empiece la atención.",
        EstadoDeExpediente.EnRevision => "Mesa de partes está revisando sus documentos.",
        EstadoDeExpediente.Observado => "Tiene una observación por corregir dentro del plazo.",
        EstadoDeExpediente.Derivado or EstadoDeExpediente.EnAtencion => "Su trámite está siendo atendido.",
        EstadoDeExpediente.ParaAprobacion => "La respuesta a su trámite está en aprobación.",
        EstadoDeExpediente.Resuelto => "Su trámite fue resuelto. Pronto recibirá la respuesta en su casilla.",
        EstadoDeExpediente.Notificado => "La respuesta a su trámite está en su casilla.",
        EstadoDeExpediente.Archivado => "El expediente fue archivado.",
        _ => "Su trámite está en proceso.",
    };

    /// <summary>
    /// Avance del expediente: presentado, pago (solo con costo), revisión, atención y respuesta. El paso «Pago» está <c>actual</c>
    /// solo con un intento de pago en curso; sin él queda <c>pendiente</c> (T363, FR-286).
    /// </summary>
    public static IReadOnlyList<PasoDeAvance> Avance(Expediente expediente, bool pagoEnCurso)
    {
        ArgumentNullException.ThrowIfNull(expediente);
        var pasos = new List<string> { "Presentado" };
        if (!expediente.CostoCongelado.EsGratuito)
        {
            pasos.Add("Pago");
        }

        pasos.AddRange(["Revisión", "Atención", "Respuesta"]);
        var actual = expediente.Estado switch
        {
            EstadoDeExpediente.PendientePago => "Pago",
            EstadoDeExpediente.EnRevision or EstadoDeExpediente.Observado => "Revisión",
            EstadoDeExpediente.Derivado or EstadoDeExpediente.EnAtencion or EstadoDeExpediente.ParaAprobacion => "Atención",
            EstadoDeExpediente.Resuelto => "Respuesta",
            _ => null, // notificado o archivado: todo hecho
        };
        var indiceActual = actual is null ? pasos.Count : pasos.IndexOf(actual);
        var enCurso = actual != "Pago" || pagoEnCurso;
        return [.. pasos.Select((p, i) => new PasoDeAvance(p, i < indiceActual ? "hecho" : i == indiceActual && enCurso ? "actual" : "pendiente"))];
    }

    private static ConstanciaVista Vista(
        Constancia c, Expediente e, string institucion, IReadOnlyDictionary<Guid, Pago> pagos,
        IReadOnlyDictionary<Guid, NotificacionDeCasilla> notificaciones)
        => new(c.Id, c.Tipo, e.NumeroVisible, e.Id, c.EmitidaEn, institucion, e.TramiteCongelado.Nombre, CodigoDeVerificacion.Formatear(c.Codigo), c.ContenidoHash,
            c.Tipo == TipoDeConstancia.Pago && c.ReferenciaId is { } pagoId ? PagoAprobadoVista.Desde(pagos.GetValueOrDefault(pagoId)) : null,
            c.Tipo == TipoDeConstancia.Notificacion && c.ReferenciaId is { } notificacionId
                ? notificaciones.GetValueOrDefault(notificacionId)?.SurteEfectoEn
                : null);

    /// <summary>Las notificaciones a las que se refieren las constancias de notificación (enmienda 20); ninguna consulta si no hay.</summary>
    private async Task<IReadOnlyDictionary<Guid, NotificacionDeCasilla>> NotificacionesDeAsync(
        IReadOnlyCollection<Constancia> constancias, CancellationToken cancelacion)
    {
        var ids = constancias.Where(c => c.Tipo == TipoDeConstancia.Notificacion && c.ReferenciaId is not null)
            .Select(c => c.ReferenciaId!.Value).Distinct().ToList();
        return ids.Count == 0 ? new Dictionary<Guid, NotificacionDeCasilla>() : await repositorio.NotificacionesAsync(ids, cancelacion);
    }

    /// <summary>Los pagos a los que se refieren las constancias de pago (T369); una sola consulta, y ninguna si no hay.</summary>
    private async Task<IReadOnlyDictionary<Guid, Pago>> PagosDeAsync(IReadOnlyCollection<Constancia> constancias, CancellationToken cancelacion)
    {
        var ids = constancias.Where(c => c.Tipo == TipoDeConstancia.Pago && c.ReferenciaId is not null).Select(c => c.ReferenciaId!.Value).Distinct().ToList();
        return ids.Count == 0 ? new Dictionary<Guid, Pago>() : await repositorio.PagosAsync(ids, cancelacion);
    }

    internal static string TipoDeContenido(string tipoCorto) => tipoCorto switch
    {
        "pdf" => "application/pdf",
        "jpeg" => "image/jpeg",
        "png" => "image/png",
        _ => "application/octet-stream",
    };
}
