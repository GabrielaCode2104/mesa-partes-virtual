using System.Globalization;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Constancias;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Presentacion;
using MesaPartes.Application.Puertos;
using MesaPartes.Application.Tramites;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Firmas;
using MesaPartes.Domain.Notificaciones;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Gestion;

/// <summary>
/// Casos de uso del personal sobre los expedientes (FR-229 a FR-240, FR-263, FR-266; R-207). Cada comando identifica a la persona
/// por su cuenta y el rol de su sesión, aplica la regla del propio expediente antes de todo (FR-240), compara la versión que vio
/// la persona (FR-238), delega la transición en el expediente y audita lo que ocurrió, también los rechazos. Si otra solicitud
/// cambió el expediente antes de guardar, no se guarda nada y responde <c>conflicto_de_estado</c>.
/// </summary>
public sealed class ServicioDeGestion(
    IRepositorioDeGestion repositorio,
    IAlmacenDeDocumentos almacen,
    ICalendarioInstitucional calendario,
    IBandejaDeSalida bandeja,
    IRegistroDeAuditoria auditoria,
    IContextoDeInstitucion contexto,
    IReloj reloj,
    IGeneradorDeCodigosDeConstancia codigos,
    OpcionesDeMensajeria? mensajeria = null,
    IGeneradorDeEntregable? entregables = null) : IGestion
{
    /// <summary>Estado del canal SMS (enmienda 30, R-232); sin opciones, apagado.</summary>
    private readonly OpcionesDeMensajeria _mensajeria = mensajeria ?? OpcionesDeMensajeria.Apagado;

    private const string EntidadExpediente = "expediente";
    private const string EntidadAdjunto = "adjunto";
    private const string EntidadNotificacion = "notificacion";
    private const string EntidadConstancia = "constancia";
    private const string EntidadFirma = "firma";

    /// <summary>Estados en que el expediente muestra su firma vigente (FR-305); al devolver para corregir deja de mostrarla.</summary>
    private static readonly HashSet<string> EstadosFirmados =
        [EstadoDeExpediente.Resuelto, EstadoDeExpediente.Notificado, EstadoDeExpediente.Archivado];

    private static readonly ErrorDeDominio NoExiste = ErrorDeDominio.NoEncontrado("no_encontrado", "El expediente no existe.");

    private static readonly ErrorDeDominio SinPermiso = ErrorDeDominio.Prohibido(
        "sin_permiso", "Su rol no permite esta bandeja ni esta acción. Use la bandeja que le corresponde.");

    /// <summary>Nombre de la vista de solo lectura que reúne lo que pasó por la oficina de la persona (enmienda 32, FR-315).</summary>
    public const string VistaDeSeguimiento = "seguimiento";

    /// <summary>Estados de un expediente abierto para el seguimiento: ni notificado ni archivado, y ya presentado y pagado.</summary>
    private static readonly string[] EstadosAbiertos =
    [
        EstadoDeExpediente.EnRevision, EstadoDeExpediente.Observado, EstadoDeExpediente.Derivado, EstadoDeExpediente.EnAtencion,
        EstadoDeExpediente.ParaAprobacion, EstadoDeExpediente.Resuelto,
    ];

    /// <summary>Vistas de bandeja por rol (FR-237) y el estado que lista cada una.</summary>
    private static readonly Dictionary<(string Rol, string Vista), string> Vistas = new()
    {
        [(Roles.MesaDePartes, "en_revision")] = EstadoDeExpediente.EnRevision,
        [(Roles.MesaDePartes, "observados")] = EstadoDeExpediente.Observado,
        [(Roles.ResponsableDeArea, "derivados")] = EstadoDeExpediente.Derivado,
        [(Roles.ResponsableDeArea, "en_atencion")] = EstadoDeExpediente.EnAtencion,
        [(Roles.Director, "para_aprobacion")] = EstadoDeExpediente.ParaAprobacion,
        [(Roles.Director, "derivados")] = EstadoDeExpediente.Derivado, // enmienda 19 (FR-237), solo con área
        [(Roles.Director, "en_atencion")] = EstadoDeExpediente.EnAtencion,

        // Enmienda 23 (FR-303), precisada por la enmienda 32: tras la firma el expediente vuelve a mesa de partes, que es la única
        // que notifica, con toda la institución.
        [(Roles.MesaDePartes, "por_notificar")] = EstadoDeExpediente.Resuelto,
        [(Roles.MesaDePartes, "notificados")] = EstadoDeExpediente.Notificado,
    };

    private static readonly ErrorDeDominio DocumentoAlterado = ErroresDelModuloDos.Obtener("documento_alterado");

    public async Task<Resultado<BandejaVista>> BandejaAsync(Guid usuarioId, string rol, string? vista, int pagina, CancellationToken cancelacion)
    {
        var actor = await repositorio.ActorAsync(usuarioId, rol, cancelacion);

        // Enmienda 32 (FR-315): el seguimiento es de solo lectura y de todo el personal con bandeja; en_tramite sigue siendo su alias
        // para mesa de partes.
        if (actor is not null && (vista == VistaDeSeguimiento || (vista == "en_tramite" && rol == Roles.MesaDePartes))
            && rol is Roles.MesaDePartes or Roles.ResponsableDeArea or Roles.Director)
        {
            var seguimiento = new FiltroDeBandeja(VistaDeSeguimiento, EstadosAbiertos, actor.AreaId, actor.Id, actor.DniIdx);
            return Resultado.Exito(await repositorio.BandejaAsync(seguimiento, Math.Max(1, pagina), reloj.AhoraUtc, cancelacion));
        }

        if (actor is null || vista is null || !Vistas.TryGetValue((rol, vista), out var estado))
        {
            return Resultado.Fallo<BandejaVista>(SinPermiso);
        }

        // Quien atiende un área solo ve la suya (el director sin área no tiene esas bandejas); mesa de partes y el director, en
        // «Para aprobación y firma», ven toda la institución en su estado.
        var exigeSuArea = TablaDeTransiciones.ExigeSuArea(estado, rol);
        if (exigeSuArea && actor.AreaId is null)
        {
            return Resultado.Fallo<BandejaVista>(SinPermiso);
        }

        var area = exigeSuArea ? actor.AreaId : null;
        var filtro = new FiltroDeBandeja(vista, [estado], area, actor.Id, actor.DniIdx);
        return Resultado.Exito(await repositorio.BandejaAsync(filtro, Math.Max(1, pagina), reloj.AhoraUtc, cancelacion));
    }

    /// <summary>Áreas de destino de una derivación (T392, FR-236): solo para quien es del personal de gestión con ese rol.</summary>
    public async Task<Resultado<IReadOnlyList<AreaDeGestionVista>>> AreasAsync(Guid usuarioId, string rol, CancellationToken cancelacion)
    {
        var actor = await repositorio.ActorAsync(usuarioId, rol, cancelacion);
        if (actor is null)
        {
            return Resultado.Fallo<IReadOnlyList<AreaDeGestionVista>>(SinPermiso);
        }

        // Enmienda 19 (FR-293): cada área dice si alguien la atiende, para avisar antes de derivar.
        var areas = await repositorio.AreasActivasAsync(cancelacion);
        var atendidas = await repositorio.AreasAtendidasAsync(cancelacion);
        return Resultado.Exito<IReadOnlyList<AreaDeGestionVista>>([.. areas.Select(a => a with { Atendida = atendidas.Contains(a.Id) })]);
    }

    public async Task<Resultado<ExpedienteDeGestionVista>> ObtenerAsync(Guid usuarioId, string rol, Guid expedienteId, CancellationToken cancelacion)
    {
        var preparado = await PrepararAsync(usuarioId, rol, expedienteId, cancelacion);
        return preparado.EsFallo
            ? Resultado.Fallo<ExpedienteDeGestionVista>(preparado.Error!)
            : await VistaAsync(preparado.Valor.Actor, preparado.Valor.Datos, cancelacion);
    }

    public async Task<Resultado<Expedientes.DocumentoDescargado>> AbrirDocumentoDelLegajoAsync(
        Guid usuarioId, string rol, Guid expedienteId, Guid documentoId, string? direccionIp, CancellationToken cancelacion)
    {
        var preparado = await PrepararAsync(usuarioId, rol, expedienteId, cancelacion);
        if (preparado.EsFallo)
        {
            return Resultado.Fallo<Expedientes.DocumentoDescargado>(preparado.Error!);
        }

        var (actor, datos) = preparado.Valor;
        var hojaDeRuta = await repositorio.HojaDeRutaAsync(expedienteId, cancelacion);
        if (!AccesoAlLegajo.Puede(actor, datos.Expediente, [.. hojaDeRuta]))
        {
            return Resultado.Fallo<Expedientes.DocumentoDescargado>(SinPermiso);
        }

        var adjuntos = await repositorio.AdjuntosDelExpedienteAsync(expedienteId, [documentoId], cancelacion);
        var adjunto = adjuntos.Count > 0 ? adjuntos[0] : null;
        var contenido = adjunto is null ? null : await almacen.LeerAsync(contexto.InstitucionId, adjunto.Id, adjunto.ClaveObjeto, cancelacion);
        if (adjunto is null || contenido is null)
        {
            return Resultado.Fallo<Expedientes.DocumentoDescargado>(ErrorDeDominio.NoEncontrado("no_encontrado", "El documento no existe."));
        }

        auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.AdjuntoDescargado, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = actor.Id,
            ActorRol = actor.Rol,
            EntidadTipo = EntidadAdjunto,
            EntidadId = adjunto.Id,
            DireccionIp = direccionIp,
        });
        await repositorio.GuardarCambiosAsync(cancelacion);
        return Resultado.Exito(new Expedientes.DocumentoDescargado(
            contenido, Expedientes.ServicioDeMisExpedientes.TipoDeContenido(adjunto.TipoContenido), adjunto.NombreOriginalEnClaro ?? "documento"));
    }

    public Task<Resultado<ExpedienteDeGestionVista>> VerificarYDerivarAsync(
        Guid usuarioId, string rol, Guid expedienteId, EntradaVerificarYDerivar entrada, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        return MoverAsync(usuarioId, rol, expedienteId, entrada.VersionEsperada, async (actor, datos, secuencia) =>
        {
            var expediente = datos.Expediente;
            var verificacion = VerificacionDeRequisitos.Crear(expediente.TramiteCongelado, datos.Relacion, entrada.Verificaciones);
            if (verificacion.EsFallo)
            {
                return Resultado.Fallo<CambioDeGestion>(verificacion.Error!);
            }

            // Enmienda 19 (FR-293): nunca se deriva a un área que nadie atiende, tampoco al paso sugerido. Si el rol o el estado no
            // permiten derivar, lo rechaza el expediente con transicion_no_permitida.
            // T517 (FR-328): el paso sugerido es el primero de la ruta cuando no es el de mesa de partes.
            var destino = entrada.AreaId ?? expediente.PasoSugeridoDeMesaDePartes()?.AreaId;
            if (destino is { } area
                && TablaDeTransiciones.Permite(expediente.Estado, AccionDeTransicion.VerificarYDerivar, actor.Rol)
                && !(await repositorio.AreasAtendidasAsync(cancelacion)).Contains(area))
            {
                return Resultado.Fallo<CambioDeGestion>(ErroresDelModuloDos.Obtener("area_sin_personal"));
            }

            return expediente.VerificarYDerivar(actor, verificacion.Valor, entrada.AreaId, entrada.PersonaId, entrada.Indicacion,
                entrada.MotivoDesvio, secuencia, reloj.AhoraUtc);
        },
        cambio => cambio.Movimientos.Any(m => m.EsDesvio)
            ? [CatalogoDeAcciones.ExpedienteVerificado, CatalogoDeAcciones.ExpedienteDerivado, CatalogoDeAcciones.ExpedienteDesvio]
            : [CatalogoDeAcciones.ExpedienteVerificado, CatalogoDeAcciones.ExpedienteDerivado],
        cancelacion: cancelacion);
    }

    public Task<Resultado<ExpedienteDeGestionVista>> ObservarAsync(
        Guid usuarioId, string rol, Guid expedienteId, EntradaObservar entrada, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        return MoverAsync(usuarioId, rol, expedienteId, entrada.VersionEsperada, async (actor, datos, secuencia) =>
        {
            var dias = await repositorio.PlazoSubsanacionDiasAsync(cancelacion);
            var calendarioDeLaInstitucion = await calendario.ObtenerAsync(cancelacion);
            return datos.Expediente.Observar(actor, entrada.Motivo, entrada.RequisitosObservados ?? [], datos.Relacion, dias,
                calendarioDeLaInstitucion.Horario, calendarioDeLaInstitucion.DiasInhabiles, secuencia, reloj.AhoraUtc,
                datos.CasillaDelSolicitante);
        },
        _ => [CatalogoDeAcciones.ExpedienteObservado],
        AvisarObservacion,
        cancelacion);
    }

    public Task<Resultado<ExpedienteDeGestionVista>> TomarAsync(
        Guid usuarioId, string rol, Guid expedienteId, int versionEsperada, CancellationToken cancelacion)
        => MoverAsync(usuarioId, rol, expedienteId, versionEsperada,
            (actor, datos, secuencia) => Task.FromResult(datos.Expediente.Tomar(actor, secuencia, reloj.AhoraUtc)),
            _ => [CatalogoDeAcciones.ExpedienteTomado],
            cancelacion: cancelacion);

    public Task<Resultado<ExpedienteDeGestionVista>> DevolverAsync(
        Guid usuarioId, string rol, Guid expedienteId, EntradaConMotivo entrada, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        return MoverAsync(usuarioId, rol, expedienteId, entrada.VersionEsperada, async (actor, datos, secuencia) =>
        {
            var hojaDeRuta = await repositorio.HojaDeRutaAsync(datos.Expediente.Id, cancelacion);
            return datos.Expediente.Devolver(actor, entrada.Motivo, hojaDeRuta, secuencia, reloj.AhoraUtc, entrada.Tipo);
        },
        _ => [CatalogoDeAcciones.ExpedienteDevuelto],
        cancelacion: cancelacion);
    }

    public async Task<Resultado<AdjuntoVista>> AdjuntarRespuestaAsync(
        Guid usuarioId, string rol, Guid expedienteId, string? nombreOriginal, ReadOnlyMemory<byte> contenido, int? versionEsperada,
        CancellationToken cancelacion)
    {
        var preparado = await PrepararAsync(usuarioId, rol, expedienteId, cancelacion);
        if (preparado.EsFallo)
        {
            return Resultado.Fallo<AdjuntoVista>(preparado.Error!);
        }

        var (actor, datos) = preparado.Valor;
        var expediente = datos.Expediente;
        if (versionEsperada is { } version && version != expediente.Version)
        {
            return Resultado.Fallo<AdjuntoVista>(await ConflictoAsync(actor, expediente.Id, cancelacion));
        }

        // FR-239: solo quien tomó el expediente, mientras lo atiende, adjunta la respuesta (también el director con área, enmienda 19).
        if (expediente.Estado != EstadoDeExpediente.EnAtencion || !TablaDeTransiciones.AtiendenSuArea.Contains(actor.Rol))
        {
            return Resultado.Fallo<AdjuntoVista>(await TransicionRechazadaAsync(
                actor, expediente.Id, ErroresDelModuloDos.Obtener("transicion_no_permitida"), cancelacion));
        }

        if (expediente.PersonaAsignadaId != actor.Id)
        {
            return Resultado.Fallo<AdjuntoVista>(ErrorDeDominio.Prohibido(
                "sin_permiso", "Solo la persona que tomó el expediente puede adjuntar la respuesta."));
        }

        // Enmienda 32 (FR-312): el documento resultado lo emite Dirección, es decir el área del paso «Aprobar y firmar» o el director.
        var esDireccion = actor.Rol == Roles.Director
            || expediente.TramiteCongelado.Ruta.Any(p => p.Accion == Domain.Tramites.AccionDePaso.AprobarFirmar && p.AreaId == actor.AreaId);
        if (!esDireccion)
        {
            return Resultado.Fallo<AdjuntoVista>(ErrorDeDominio.Prohibido(
                "sin_permiso", "El documento resultado lo adjunta el área de Dirección o el director."));
        }

        var documento = ReglasDeDocumentos.Validar(contenido.Span);
        var cupo = await repositorio.CupoDelExpedienteAsync(expediente.Id, cancelacion);
        Resultado aceptado = documento.EsFallo
            ? documento
            : documento.Valor.Formato != FormatoDeDocumento.Pdf
                ? Resultado.Fallo(ErroresDelModuloDos.Obtener("archivo_no_permitido"))
                : ReglasDeDocumentos.ComprobarCupo(cupo.Archivos, cupo.Bytes, documento.Valor.Tamano);
        if (aceptado.EsFallo)
        {
            Auditar(CatalogoDeAcciones.AdjuntoRechazado, ResultadoDeAuditoria.Fallo, actor, expediente.Id, aceptado.Error!.Codigo);
            return Resultado.Fallo<AdjuntoVista>(aceptado.Error!);
        }

        var adjunto = Adjunto.DeRespuesta(contexto.InstitucionId, expediente.Id, nombreOriginal, documento.Valor, reloj.AhoraUtc);
        await almacen.GuardarAsync(contexto.InstitucionId, adjunto.Id, adjunto.ClaveObjeto, contenido, cancelacion);
        repositorio.Agregar(adjunto);
        auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.AdjuntoSubido, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = actor.Id,
            ActorRol = actor.Rol,
            EntidadTipo = EntidadAdjunto,
            EntidadId = adjunto.Id,
        });

        bool guardado;
        try
        {
            guardado = await repositorio.GuardarCambiosAsync(cancelacion);
        }
        catch
        {
            await almacen.EliminarAsync(adjunto.ClaveObjeto, CancellationToken.None); // no deja objetos huérfanos
            throw;
        }

        if (!guardado)
        {
            await almacen.EliminarAsync(adjunto.ClaveObjeto, CancellationToken.None);
            return Resultado.Fallo<AdjuntoVista>(await ConflictoAsync(actor, expediente.Id, cancelacion));
        }

        return Resultado.Exito(new AdjuntoVista(
            adjunto.Id, adjunto.Rol, null, adjunto.NombreOriginalEnClaro!, adjunto.TipoContenido, adjunto.TamanoBytes, adjunto.Sha256,
            adjunto.SubidoEn));
    }

    /// <summary>Estados en que una oficina puede adjuntar documentos internos (enmienda 32, FR-311).</summary>
    private static readonly HashSet<string> EstadosConDocumentosInternos =
        [EstadoDeExpediente.EnRevision, EstadoDeExpediente.Derivado, EstadoDeExpediente.EnAtencion, EstadoDeExpediente.ParaAprobacion];

    public async Task<Resultado<AdjuntoVista>> AdjuntarDocumentoInternoAsync(
        Guid usuarioId, string rol, Guid expedienteId, string? nombreOriginal, ReadOnlyMemory<byte> contenido, int? versionEsperada,
        CancellationToken cancelacion)
    {
        var preparado = await PrepararAsync(usuarioId, rol, expedienteId, cancelacion);
        if (preparado.EsFallo)
        {
            return Resultado.Fallo<AdjuntoVista>(preparado.Error!);
        }

        var (actor, datos) = preparado.Valor;
        var expediente = datos.Expediente;
        if (versionEsperada is { } version && version != expediente.Version)
        {
            return Resultado.Fallo<AdjuntoVista>(await ConflictoAsync(actor, expediente.Id, cancelacion));
        }

        // FR-311: solo la oficina que tiene el expediente en su poder. Mesa de partes lo tiene mientras está en revisión y el
        // director, mientras está para aprobación (esa bandeja es de toda la institución).
        var enSuPoder = actor.Rol switch
        {
            Roles.MesaDePartes => expediente.Estado == EstadoDeExpediente.EnRevision,
            Roles.Director => expediente.Estado == EstadoDeExpediente.ParaAprobacion || TieneElExpedienteSuArea(actor, expediente),
            _ => TieneElExpedienteSuArea(actor, expediente),
        };
        if (!enSuPoder)
        {
            return Resultado.Fallo<AdjuntoVista>(ErrorDeDominio.Prohibido(
                "sin_permiso", "Solo la oficina que tiene el expediente puede adjuntar documentos internos."));
        }

        if (!EstadosConDocumentosInternos.Contains(expediente.Estado))
        {
            return Resultado.Fallo<AdjuntoVista>(await TransicionRechazadaAsync(
                actor, expediente.Id, ErroresDelModuloDos.Obtener("transicion_no_permitida"), cancelacion));
        }

        var documento = ReglasDeDocumentos.Validar(contenido.Span);
        var cupo = await repositorio.CupoDeInternosAsync(expediente.Id, cancelacion);
        Resultado aceptado = documento.EsFallo
            ? documento
            : ReglasDeDocumentos.ComprobarCupo(cupo.Archivos, cupo.Bytes, documento.Valor.Tamano);
        if (aceptado.EsFallo)
        {
            Auditar(CatalogoDeAcciones.AdjuntoRechazado, ResultadoDeAuditoria.Fallo, actor, expediente.Id, aceptado.Error!.Codigo);
            return Resultado.Fallo<AdjuntoVista>(aceptado.Error!);
        }

        var adjunto = Adjunto.DeInterno(
            contexto.InstitucionId, expediente.Id, nombreOriginal, documento.Valor, actor.AreaId ?? expediente.AreaActualId, actor.Id, reloj.AhoraUtc);
        await almacen.GuardarAsync(contexto.InstitucionId, adjunto.Id, adjunto.ClaveObjeto, contenido, cancelacion);
        repositorio.Agregar(adjunto);
        Auditar(CatalogoDeAcciones.AdjuntoSubido, actor, EntidadAdjunto, adjunto.Id);

        bool guardado;
        try
        {
            guardado = await repositorio.GuardarCambiosAsync(cancelacion);
        }
        catch
        {
            await almacen.EliminarAsync(adjunto.ClaveObjeto, CancellationToken.None); // no deja objetos huérfanos
            throw;
        }

        if (!guardado)
        {
            await almacen.EliminarAsync(adjunto.ClaveObjeto, CancellationToken.None);
            return Resultado.Fallo<AdjuntoVista>(await ConflictoAsync(actor, expediente.Id, cancelacion));
        }

        return Resultado.Exito(new AdjuntoVista(
            adjunto.Id, adjunto.Rol, null, adjunto.NombreOriginalEnClaro!, adjunto.TipoContenido, adjunto.TamanoBytes, adjunto.Sha256,
            adjunto.SubidoEn));
    }

    private static bool TieneElExpedienteSuArea(ActorDeGestion actor, Expediente expediente)
        => expediente.PersonaAsignadaId == actor.Id || (actor.AreaId is { } area && area == expediente.AreaActualId);

    public Task<Resultado<ExpedienteDeGestionVista>> DarVistoBuenoYDerivarAsync(
        Guid usuarioId, string rol, Guid expedienteId, EntradaVistoBuenoYDerivar entrada, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        return MoverAsync(usuarioId, rol, expedienteId, entrada.VersionEsperada, async (actor, datos, secuencia) =>
        {
            var expediente = datos.Expediente;

            // FR-293: nunca se deriva a un área que nadie atiende, tampoco al paso sugerido.
            var destino = entrada.AreaDestinoId ?? expediente.TramiteCongelado.Ruta.FirstOrDefault(p => p.Orden == expediente.PasoRutaActual + 1)?.AreaId;
            var tienePasoDeVistoBueno = expediente.TramiteCongelado.Ruta.Any(
                p => p.AreaId == expediente.AreaActualId && p.Accion == Domain.Tramites.AccionDePaso.RevisarVistoBueno);
            if (destino is { } area
                && tienePasoDeVistoBueno
                && TablaDeTransiciones.Permite(expediente.Estado, AccionDeTransicion.Derivar, actor.Rol)
                && !(await repositorio.AreasAtendidasAsync(cancelacion)).Contains(area))
            {
                return Resultado.Fallo<CambioDeGestion>(ErroresDelModuloDos.Obtener("area_sin_personal"));
            }

            // FR-313: el visto bueno lleva nombre y cargo de quien lo da; la fecha y la hora son las del movimiento; no es una firma.
            var identidad = await repositorio.IdentidadAsync(actor.Id, actor.Rol, actor.AreaId, cancelacion);
            var etiqueta = EtiquetasDeFirma.VistoBueno(identidad.Nombre, identidad.Cargo, identidad.Area);
            return expediente.DarVistoBuenoYDerivar(actor, entrada.AreaDestinoId, entrada.MotivoDesvio, etiqueta, secuencia, reloj.AhoraUtc);
        },
        cambio => cambio.Movimientos.Any(m => m.EsDesvio)
            ? [CatalogoDeAcciones.ExpedienteDerivado, CatalogoDeAcciones.ExpedienteDesvio]
            : [CatalogoDeAcciones.ExpedienteDerivado],
        cancelacion: cancelacion);
    }

    public Task<Resultado<ExpedienteDeGestionVista>> EnviarAAprobacionAsync(
        Guid usuarioId, string rol, Guid expedienteId, int versionEsperada, CancellationToken cancelacion)
        => MoverAsync(usuarioId, rol, expedienteId, versionEsperada, async (actor, datos, secuencia) =>
        {
            var tieneRespuesta = await repositorio.TieneDocumentoDeRespuestaAsync(datos.Expediente.Id, cancelacion);
            return datos.Expediente.EnviarAAprobacion(actor, tieneRespuesta, secuencia, reloj.AhoraUtc);
        },
        _ => [CatalogoDeAcciones.ExpedienteEnviadoAAprobacion],
        cancelacion: cancelacion);

    public Task<Resultado<ExpedienteDeGestionVista>> ArchivarAsync(
        Guid usuarioId, string rol, Guid expedienteId, EntradaConMotivo entrada, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        return MoverAsync(usuarioId, rol, expedienteId, entrada.VersionEsperada, async (actor, datos, secuencia) =>
        {
            // Un observado se archiva como no presentado (FR-231); cualquier otro estado, como archivo del notificado (enmienda
            // 23, FR-303), que el expediente rechaza si no está notificado.
            if (datos.Expediente.Estado != EstadoDeExpediente.Observado)
            {
                return datos.Expediente.Archivar(actor, entrada.Motivo, secuencia, reloj.AhoraUtc);
            }

            var observacion = await repositorio.ObservacionPendienteAsync(datos.Expediente.Id, cancelacion);
            return observacion is null
                ? Resultado.Fallo<CambioDeGestion>(ErroresDelModuloDos.Obtener("transicion_no_permitida"))
                : datos.Expediente.ArchivarComoNoPresentado(actor, entrada.Motivo, observacion, secuencia, reloj.AhoraUtc);
        },
        _ => [CatalogoDeAcciones.ExpedienteArchivado],
        cancelacion: cancelacion);
    }

    /// <summary>
    /// El director aprueba o deniega y firma (FR-246, FR-302): la huella se recalcula sobre el documento de respuesta vigente tal
    /// como está guardado en el almacén. Quien no es director recibe <c>sin_permiso</c>. Si el documento no está en el almacén,
    /// se trata como si faltara.
    /// </summary>
    public Task<Resultado<ExpedienteDeGestionVista>> ResolverAsync(
        Guid usuarioId, string rol, Guid expedienteId, EntradaResolver entrada, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        return MoverAsync(usuarioId, rol, expedienteId, entrada.VersionEsperada, async (actor, datos, secuencia) =>
        {
            if (actor.Rol != Roles.Director)
            {
                return Resultado.Fallo<CambioDeGestion>(SinPermiso);
            }

            var expediente = datos.Expediente;
            DocumentoAFirmar? documento = null;

            // El documento solo se lee del almacén si el estado permite firmar; si no, lo rechaza el expediente.
            if (TablaDeTransiciones.Permite(expediente.Estado, AccionDeTransicion.Resolver, actor.Rol)
                && await repositorio.DocumentoDeRespuestaVigenteAsync(expediente.Id, cancelacion) is { } adjunto
                && await almacen.LeerAsync(contexto.InstitucionId, adjunto.Id, adjunto.ClaveObjeto, cancelacion) is { } contenido)
            {
                documento = new DocumentoAFirmar(adjunto, contenido);
            }

            // T495 (FR-326): nombre, cargo y área salen de la cuenta ahora y quedan congelados en la firma.
            var identidad = await repositorio.IdentidadAsync(actor.Id, actor.Rol, actor.AreaId, cancelacion);
            var firmante = new DatosDelFirmante(identidad.Nombre, identidad.Cargo, identidad.Area, codigos.Generar());
            return expediente.Resolver(actor, entrada.Resultado, entrada.Motivo, documento, secuencia, reloj.AhoraUtc, firmante);
        },
        _ => [CatalogoDeAcciones.ExpedienteResuelto],
        cancelacion: cancelacion);
    }

    /// <remarks>
    /// El director y los demás roles reciben <c>sin_permiso</c>, igual que el responsable de otra área. Antes de depositar se
    /// recalcula la huella del documento firmado tal como está en el almacén: si cambió o ya no está, responde
    /// <c>documento_alterado</c>, lo registra en la auditoría y no cambia nada (FR-304). La notificación, su constancia, los
    /// mensajes de los avisos y las auditorías van en el mismo guardado; si otra solicitud notificó antes (versión o índice único de
    /// FR-307), no queda nada y los avisos no se publican.
    /// </remarks>
    public Task<Resultado<ExpedienteDeGestionVista>> NotificarAsync(
        Guid usuarioId, string rol, Guid expedienteId, int versionEsperada, CancellationToken cancelacion)
        => MoverAsync(usuarioId, rol, expedienteId, versionEsperada, async (actor, datos, secuencia) =>
        {
            // Enmienda 32 (FR-303): solo mesa de partes notifica; el resto de roles recibe sin_permiso.
            if (actor.Rol != Roles.MesaDePartes)
            {
                return Resultado.Fallo<CambioDeGestion>(SinPermiso);
            }

            var expediente = datos.Expediente;
            if (!TablaDeTransiciones.Permite(expediente.Estado, AccionDeTransicion.Notificar, actor.Rol)
                || await repositorio.FirmaVigenteAsync(expediente.Id, cancelacion) is not { } vigente)
            {
                return Resultado.Fallo<CambioDeGestion>(ErroresDelModuloDos.Obtener("transicion_no_permitida"));
            }

            var contenido = await almacen.LeerAsync(contexto.InstitucionId, vigente.Documento.Id, vigente.Documento.ClaveObjeto, cancelacion);
            if (contenido is null || !vigente.Firma.Verificar(contenido).DocumentoIntegro)
            {
                AuditarAlteracion(actor, vigente.Firma);
                await repositorio.GuardarCambiosAsync(cancelacion);
                return Resultado.Fallo<CambioDeGestion>(DocumentoAlterado);
            }

            var casilla = datos.CasillaDelSolicitante
                ?? throw new InvalidOperationException("El solicitante del expediente no tiene casilla en la institución.");
            // T496 (FR-316): el entregable se genera después de comprobar el original y antes de cambiar nada; si falla, lanza
            // y no se deposita nada. El original no se toca.
            byte[]? entregable = null;
            if (entregables is not null && EtiquetasDeFirma.Firmada(vigente.Firma) is { } etiqueta)
            {
                entregable = await entregables.GenerarAsync(
                    contenido, etiqueta, $"Respuesta del expediente {expediente.NumeroVisible}",
                    await repositorio.NombreDeLaInstitucionAsync(cancelacion), cancelacion);
            }

            var calendarioDeLaInstitucion = await calendario.ObtenerAsync(cancelacion);
            var notificado = expediente.Notificar(actor, vigente.Firma, casilla, calendarioDeLaInstitucion.Horario,
                calendarioDeLaInstitucion.DiasInhabiles, secuencia, reloj.AhoraUtc);
            if (entregable is not null && notificado.EsExito && notificado.Valor.Notificacion is { } deposito)
            {
                // Otro objeto cifrado, con su propia clave y huella, junto al original (R-234); las firmas anteriores a T495 no lo tienen.
                // La clave sigue el formato de los documentos del expediente que acepta el almacén; el id es el de la notificación.
                var clave = $"instituciones/{contexto.InstitucionId:D}/expedientes/{expediente.Id:D}/{deposito.Id:D}";
                await almacen.GuardarAsync(contexto.InstitucionId, deposito.Id, clave, entregable, cancelacion);
                deposito.RegistrarEntregable(clave, ReglasDeDocumentos.Huella(entregable));
            }

            return notificado;
        },
        _ => [CatalogoDeAcciones.ExpedienteNotificado],
        AvisarRespuesta,
        cancelacion);

    /// <summary>
    /// Pasos comunes de un movimiento: la persona y el expediente (con la regla del propio expediente), la versión vista, la
    /// transición del dominio, la hoja de ruta, la auditoría y el guardado con control de versión. Devuelve la vista actualizada.
    /// </summary>
    private async Task<Resultado<ExpedienteDeGestionVista>> MoverAsync(
        Guid usuarioId, string rol, Guid expedienteId, int versionEsperada,
        Func<ActorDeGestion, ExpedienteParaGestion, int, Task<Resultado<CambioDeGestion>>> mover,
        Func<CambioDeGestion, IReadOnlyList<string>> accionesAuditadas,
        Action<ExpedienteParaGestion, CambioDeGestion>? despues = null,
        CancellationToken cancelacion = default)
    {
        var preparado = await PrepararAsync(usuarioId, rol, expedienteId, cancelacion);
        if (preparado.EsFallo)
        {
            return Resultado.Fallo<ExpedienteDeGestionVista>(preparado.Error!);
        }

        var (actor, datos) = preparado.Valor;
        var expediente = datos.Expediente;
        if (expediente.Version != versionEsperada)
        {
            return Resultado.Fallo<ExpedienteDeGestionVista>(await ConflictoAsync(actor, expediente.Id, cancelacion));
        }

        var secuencia = await repositorio.SiguienteSecuenciaAsync(expediente.Id, cancelacion);
        var cambio = await mover(actor, datos, secuencia);
        if (cambio.EsFallo)
        {
            return Resultado.Fallo<ExpedienteDeGestionVista>(cambio.Error!.Codigo == "transicion_no_permitida"
                ? await TransicionRechazadaAsync(actor, expediente.Id, cambio.Error, cancelacion)
                : cambio.Error);
        }

        foreach (var movimiento in cambio.Valor.Movimientos)
        {
            repositorio.Agregar(movimiento);
        }

        foreach (var verificacion in cambio.Valor.Verificaciones)
        {
            repositorio.Agregar(verificacion);
        }

        if (cambio.Valor.Observacion is { } observacion)
        {
            repositorio.Agregar(observacion);
        }

        foreach (var accion in accionesAuditadas(cambio.Valor))
        {
            Auditar(accion, ResultadoDeAuditoria.Exito, actor, expediente.Id);
        }

        // FR-246: la firma electrónica simple y su auditoría, en el mismo guardado que el movimiento.
        if (cambio.Valor.Firma is { } firma)
        {
            repositorio.Agregar(firma);
            Auditar(CatalogoDeAcciones.FirmaRegistrada, actor, EntidadFirma, firma.Id);
        }

        // Enmienda 20 (FR-244, FR-294): la notificación de la observación y su constancia, en el mismo guardado.
        if (cambio.Valor.Notificacion is { } notificacion)
        {
            // T495 (FR-326): la constancia de la respuesta repite la etiqueta de la firma que se entrega.
            var etiquetaDeFirma = notificacion.Tipo == TipoDeNotificacion.Respuesta
                && await repositorio.FirmaVigenteAsync(expediente.Id, cancelacion) is { } vigente
                    && EtiquetasDeFirma.Firmada(vigente.Firma) is { } etiquetaVigente
                    ? EtiquetasDeFirma.Completa(etiquetaVigente)
                    : null;
            var constancia = ConstanciaDeNotificacion(expediente, notificacion, etiquetaDeFirma);
            repositorio.Agregar(notificacion);
            repositorio.Agregar(constancia);
            Auditar(CatalogoDeAcciones.NotificacionDepositada, actor, EntidadNotificacion, notificacion.Id);
            Auditar(CatalogoDeAcciones.ConstanciaEmitida, actor, EntidadConstancia, constancia.Id);
        }

        despues?.Invoke(datos, cambio.Valor);
        if (!await repositorio.GuardarCambiosAsync(cancelacion))
        {
            return Resultado.Fallo<ExpedienteDeGestionVista>(await ConflictoAsync(actor, expediente.Id, cancelacion));
        }

        // Los avisos encolados en «despues» se publican solo después de guardar (IBandejaDeSalida); si el proceso muere antes,
        // el barrido recurrente los publica (T408).
        if (despues is not null)
        {
            await bandeja.PublicarPendientesAsync(cancelacion);
        }

        return await VistaAsync(actor, datos, cancelacion);
    }

    /// <summary>La persona del personal y el expediente; rechaza y audita si el expediente es propio (FR-240).</summary>
    private async Task<Resultado<(ActorDeGestion Actor, ExpedienteParaGestion Datos)>> PrepararAsync(
        Guid usuarioId, string rol, Guid expedienteId, CancellationToken cancelacion)
    {
        var actor = await repositorio.ActorAsync(usuarioId, rol, cancelacion);
        if (actor is null)
        {
            return Resultado.Fallo<(ActorDeGestion, ExpedienteParaGestion)>(SinPermiso);
        }

        var datos = await repositorio.ExpedienteAsync(expedienteId, cancelacion);
        if (datos is null)
        {
            return Resultado.Fallo<(ActorDeGestion, ExpedienteParaGestion)>(NoExiste);
        }

        if (ReglaDelPropioExpediente.EsPropio(actor, datos.Expediente.SolicitanteId, datos.SolicitanteDniIdx, datos.BeneficiarioDniIdx))
        {
            Auditar(CatalogoDeAcciones.ExpedienteAccesoDenegadoPropio, ResultadoDeAuditoria.Fallo, actor, expedienteId);
            await repositorio.GuardarCambiosAsync(cancelacion);
            return Resultado.Fallo<(ActorDeGestion, ExpedienteParaGestion)>(ErroresDelModuloDos.Obtener("expediente_propio"));
        }

        return Resultado.Exito((actor, datos));
    }

    private async Task<Resultado<ExpedienteDeGestionVista>> VistaAsync(ActorDeGestion actor, ExpedienteParaGestion datos, CancellationToken cancelacion)
    {
        var expediente = datos.Expediente;
        var vista = await repositorio.VistaAsync(expediente.Id, cancelacion);
        if (vista is null)
        {
            return Resultado.Fallo<ExpedienteDeGestionVista>(NoExiste);
        }

        // T395 (enmienda 17): la observación vigente solo con el expediente observado, y el plazo de subsanación de la institución.
        var pendiente = expediente.Estado == EstadoDeExpediente.Observado
            ? await repositorio.ObservacionPendienteAsync(expediente.Id, cancelacion)
            : null;

        // T399 (enmienda 19): documentos vigentes y reemplazados, y lo observado y lo subsanado en la hoja de ruta.
        var observaciones = await repositorio.ObservacionesAsync(expediente.Id, cancelacion);
        var hojaDeRuta = await repositorio.HojaDeRutaAsync(expediente.Id, cancelacion);
        var conDocumentos = DocumentosDelExpediente.Aplicar(vista, expediente.TramiteCongelado, observaciones, hojaDeRuta);
        return Resultado.Exito(conDocumentos with
        {
            // Enmienda 32 (FR-308): el legajo solo lo ve quien lo tiene, ya pasó por él o tiene un paso pendiente.
            Legajo = AccesoAlLegajo.Puede(actor, expediente, [.. hojaDeRuta]) ? AccesoAlLegajo.Agrupar(conDocumentos.Adjuntos) : null,
            AccionesPermitidas = AccionesPermitidas(actor, expediente),
            Observacion = pendiente is null
                ? null
                : Expedientes.ServicioDeMisExpedientes.VistaDeObservacion(pendiente, expediente.TramiteCongelado, reloj.AhoraUtc,
                    await repositorio.SurteEfectoDeLaObservacionAsync(pendiente.Id, cancelacion))
                    with { RequisitosObservados = null }, // el contrato del personal no la declara
            PlazoSubsanacionDias = await repositorio.PlazoSubsanacionDiasAsync(cancelacion),
            Firma = EstadosFirmados.Contains(expediente.Estado) ? await FirmaVerificadaAsync(actor, expediente.Id, cancelacion) : null,
            NotificacionPrevista = await NotificacionPrevistaAsync(actor, datos, cancelacion),
            Notificacion = expediente.Estado is EstadoDeExpediente.Notificado or EstadoDeExpediente.Archivado
                ? NotificacionDeLaRespuesta(await repositorio.NotificacionDeRespuestaAsync(expediente.Id, cancelacion))
                : null,
        });
    }

    /// <summary>
    /// A dónde irán los avisos y cuándo surtiría efecto la notificación si se hiciera ahora (enmienda 23, FR-250, FR-305): solo con
    /// el expediente resuelto y para quien puede notificarlo.
    /// </summary>
    private async Task<NotificacionPrevistaVista?> NotificacionPrevistaAsync(
        ActorDeGestion actor, ExpedienteParaGestion datos, CancellationToken cancelacion)
    {
        var expediente = datos.Expediente;
        if (expediente.Estado != EstadoDeExpediente.Resuelto || actor.Rol != Roles.MesaDePartes)
        {
            return null;
        }

        var calendarioDeLaInstitucion = await calendario.ObtenerAsync(cancelacion);
        var ahora = reloj.AhoraUtc;
        var efecto = NotificacionDeCasilla.SurteEfecto(ahora, calendarioDeLaInstitucion.Horario, calendarioDeLaInstitucion.DiasInhabiles);
        if (efecto.EsFallo)
        {
            return null; // sin horario de atención no se puede notificar; la acción lo dirá al intentarlo
        }

        return new NotificacionPrevistaVista(
            DatosOcultos.Correo(datos.CorreoDelSolicitante),
            CelularParaAvisos(datos) is { } celular ? DatosOcultos.Celular(celular) : null,
            efecto.Valor, efecto.Valor == ahora);
    }

    /// <summary>
    /// La respuesta notificada para el personal (FR-305, FR-306), con el estado de cada aviso leído de su mensaje. Una notificación
    /// sin mensaje de correo figura con el correo fallido, porque el aviso que exige FR-249 no salió; sin SMS, el SMS se omite.
    /// </summary>
    private static NotificacionDeGestionVista? NotificacionDeLaRespuesta(NotificacionDeRespuesta? respuesta)
    {
        if (respuesta is null)
        {
            return null;
        }

        var n = respuesta.Notificacion;
        return new NotificacionDeGestionVista(
            n.DepositadaEn, n.SurteEfectoEn, respuesta.Constancia.Id, CodigoDeVerificacion.Formatear(respuesta.Constancia.Codigo),
            n.PrimeraLecturaEn, n.PlazoConfirmacionHasta,
            Notificaciones.AvisosDeNotificacion.Estado(respuesta.Correo) ?? EstadoDeAviso.Fallido,
            Notificaciones.AvisosDeNotificacion.Estado(respuesta.Sms));
    }

    /// <summary>
    /// La firma vigente comprobada contra el documento guardado (FR-246, escenario 9; R-211): si la huella ya no coincide, o el
    /// documento falta en el almacén, la informa como posible alteración y lo registra en la auditoría.
    /// </summary>
    private async Task<FirmaDeGestionVista?> FirmaVerificadaAsync(ActorDeGestion actor, Guid expedienteId, CancellationToken cancelacion)
    {
        if (await repositorio.FirmaVigenteAsync(expedienteId, cancelacion) is not { } vigente)
        {
            return null;
        }

        var (firma, documento) = (vigente.Firma, vigente.Documento);
        var contenido = await almacen.LeerAsync(contexto.InstitucionId, documento.Id, documento.ClaveObjeto, cancelacion);
        var verificacion = contenido is null ? null : firma.Verificar(contenido);
        var integro = verificacion?.DocumentoIntegro ?? false;
        if (!integro)
        {
            AuditarAlteracion(actor, firma);
            await repositorio.GuardarCambiosAsync(cancelacion);
        }

        return new FirmaDeGestionVista(
            vigente.Firmante, firma.FirmadoEn, firma.Resultado, firma.Sha256, integro, verificacion?.Sha256Actual,
            EtiquetasDeFirma.Firmada(firma));
    }

    /// <summary>Posible alteración del documento firmado (FR-246, FR-304), en la auditoría y sin datos personales.</summary>
    private void AuditarAlteracion(ActorDeGestion actor, Firma firma)
        => auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.FirmaAlteracionDetectada, ResultadoDeAuditoria.Fallo)
        {
            ActorUsuarioId = actor.Id,
            ActorRol = actor.Rol,
            EntidadTipo = EntidadFirma,
            EntidadId = firma.Id,
            Motivo = "documento_alterado",
        });

    /// <summary>
    /// Acciones de la tabla de transiciones que la persona puede hacer ahora; quien atiende un área, solo en su área (el director
    /// en derivado y en atención, enmienda 19, y al archivar un notificado, enmienda 23).
    /// </summary>
    private static List<string> AccionesPermitidas(ActorDeGestion actor, Expediente expediente)
    {
        var soloEnSuArea = TablaDeTransiciones.ExigeSuArea(expediente.Estado, actor.Rol)
            || (actor.Rol == Roles.Director && expediente.Estado == EstadoDeExpediente.Notificado);
        if (soloEnSuArea && actor.AreaId != expediente.AreaActualId)
        {
            return [];
        }

        return [.. AccionDeTransicion.Todas.Where(a => TablaDeTransiciones.Permite(expediente.Estado, a, actor.Rol))];
    }

    private async Task<ErrorDeDominio> ConflictoAsync(ActorDeGestion actor, Guid expedienteId, CancellationToken cancelacion)
    {
        Auditar(CatalogoDeAcciones.ExpedienteConflictoDeEstado, ResultadoDeAuditoria.Fallo, actor, expedienteId);
        await repositorio.GuardarCambiosAsync(cancelacion);
        return ErroresDelModuloDos.Obtener("conflicto_de_estado");
    }

    private async Task<ErrorDeDominio> TransicionRechazadaAsync(
        ActorDeGestion actor, Guid expedienteId, ErrorDeDominio error, CancellationToken cancelacion)
    {
        Auditar(CatalogoDeAcciones.ExpedienteTransicionRechazada, ResultadoDeAuditoria.Fallo, actor, expedienteId, error.Codigo);
        await repositorio.GuardarCambiosAsync(cancelacion);
        return error;
    }

    /// <summary>
    /// Avisa de la observación por correo y, con la notificación en la casilla, también por SMS si el solicitante tiene celular
    /// (enmienda 20, FR-249, FR-294). Los mensajes llevan el número y cuándo surte efecto, nunca el motivo. La notificación anota
    /// sus mensajes para leer de ellos el estado de los avisos (enmienda 23, FR-306).
    /// </summary>
    private void AvisarObservacion(ExpedienteParaGestion datos, CambioDeGestion cambio)
    {
        var parametros = new Dictionary<string, string> { ["numero"] = datos.Expediente.NumeroVisible };
        if (cambio.Notificacion is { } notificacion)
        {
            parametros["surte_efecto"] = SurteEfectoDelAviso(notificacion);
        }

        Guid? correo = string.IsNullOrWhiteSpace(datos.CorreoDelSolicitante)
            ? null
            : bandeja.Encolar(CanalDeMensaje.Correo, PlantillasDeGestion.ExpedienteObservado, datos.CorreoDelSolicitante, parametros);
        var celular = CelularParaAvisos(datos);
        Guid? sms = cambio.Notificacion is null || celular is null
            ? null
            : bandeja.Encolar(CanalDeMensaje.Sms, PlantillasDeGestion.ExpedienteObservado, celular, parametros);
        cambio.Notificacion?.RegistrarAvisos(correo, sms);
    }

    /// <summary>
    /// Avisa de la respuesta por correo y, si el solicitante tiene celular, por SMS (enmienda 23, FR-249, FR-305): el número y cuándo
    /// surte efecto, sin el resultado, el motivo ni nombres. La notificación anota sus mensajes (FR-306).
    /// </summary>
    private void AvisarRespuesta(ExpedienteParaGestion datos, CambioDeGestion cambio)
    {
        var notificacion = cambio.Notificacion ?? throw new InvalidOperationException("Notificar no depositó la respuesta.");
        var parametros = new Dictionary<string, string>
        {
            ["numero"] = datos.Expediente.NumeroVisible,
            ["surte_efecto"] = SurteEfectoDelAviso(notificacion),
        };

        Guid? correo = string.IsNullOrWhiteSpace(datos.CorreoDelSolicitante)
            ? null
            : bandeja.Encolar(CanalDeMensaje.Correo, PlantillasDeGestion.RespuestaNotificada, datos.CorreoDelSolicitante, parametros);
        var celular = CelularParaAvisos(datos);
        Guid? sms = celular is null
            ? null
            : bandeja.Encolar(CanalDeMensaje.Sms, PlantillasDeGestion.RespuestaNotificada, celular, parametros);
        notificacion.RegistrarAvisos(correo, sms);
    }

    /// <summary>
    /// El celular al que se avisa por SMS, o <c>null</c> si no hay SMS: con el canal apagado nunca (enmienda 30, R-232); con el
    /// canal encendido, el que entrega el repositorio, que solo trae un celular verificado.
    /// </summary>
    private string? CelularParaAvisos(ExpedienteParaGestion datos)
        => _mensajeria.SmsEncendido && !string.IsNullOrWhiteSpace(datos.CelularDelSolicitante) ? datos.CelularDelSolicitante : null;

    /// <summary>Fecha y hora de efecto en Lima para el texto de los avisos, por ejemplo <c>07/09/2026 8:00 a. m.</c> (T480).</summary>
    private static string SurteEfectoDelAviso(NotificacionDeCasilla notificacion)
        => Compartido.FormatoDeFechas.FechaYHora(notificacion.SurteEfectoEn);

    /// <summary>
    /// Constancia de notificación (FR-244, enmienda 20): emitida al depositar, con la fecha de efecto en su contenido y la
    /// notificación como referencia.
    /// </summary>
    private Constancia ConstanciaDeNotificacion(Expediente expediente, NotificacionDeCasilla notificacion, string? etiquetaDeFirma)
        => Constancia.Emitir(contexto.InstitucionId, expediente.Id, new ContenidoDeConstancia(
            TipoDeConstancia.Notificacion, NumeroDeExpediente.Crear(expediente.Anio, expediente.Numero), notificacion.DepositadaEn,
            contexto.InstitucionId, expediente.TramiteCongelado.Nombre, null, codigos.Generar(), notificacion.SurteEfectoEn, etiquetaDeFirma),
            notificacion.Id);

    private void Auditar(string accion, ActorDeGestion actor, string entidadTipo, Guid entidadId)
        => auditoria.Registrar(new SolicitudDeAuditoria(accion, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = actor.Id,
            ActorRol = actor.Rol,
            EntidadTipo = entidadTipo,
            EntidadId = entidadId,
        });

    private void Auditar(string accion, string resultado, ActorDeGestion actor, Guid expedienteId, string? motivo = null)
        => auditoria.Registrar(new SolicitudDeAuditoria(accion, resultado)
        {
            ActorUsuarioId = actor.Id,
            ActorRol = actor.Rol,
            EntidadTipo = EntidadExpediente,
            EntidadId = expedienteId,
            Motivo = motivo,
        });
}
