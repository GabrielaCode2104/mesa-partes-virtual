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
    IGeneradorDeCodigosDeConstancia codigos) : IGestion
{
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
    };

    public async Task<Resultado<BandejaVista>> BandejaAsync(Guid usuarioId, string rol, string? vista, int pagina, CancellationToken cancelacion)
    {
        var actor = await repositorio.ActorAsync(usuarioId, rol, cancelacion);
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
            : await VistaAsync(preparado.Valor.Actor, preparado.Valor.Datos.Expediente, cancelacion);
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
            var destino = entrada.AreaId ?? expediente.TramiteCongelado.Ruta.FirstOrDefault(p => p.Orden == expediente.PasoRutaActual + 1)?.AreaId;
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
            return datos.Expediente.Devolver(actor, entrada.Motivo, hojaDeRuta, secuencia, reloj.AhoraUtc);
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
            // En el corte 4 solo se archiva un observado como no presentado; archivar un notificado llega con el corte 5.
            var observacion = datos.Expediente.Estado == EstadoDeExpediente.Observado
                ? await repositorio.ObservacionPendienteAsync(datos.Expediente.Id, cancelacion)
                : null;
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

            return expediente.Resolver(actor, entrada.Resultado, entrada.Motivo, documento, secuencia, reloj.AhoraUtc);
        },
        _ => [CatalogoDeAcciones.ExpedienteResuelto],
        cancelacion: cancelacion);
    }

    public Task<Resultado<ExpedienteDeGestionVista>> NotificarAsync(
        Guid usuarioId, string rol, Guid expedienteId, int versionEsperada, CancellationToken cancelacion)
        => throw new NotImplementedException();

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
            var constancia = ConstanciaDeNotificacion(expediente, notificacion);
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

        return await VistaAsync(actor, expediente, cancelacion);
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

    private async Task<Resultado<ExpedienteDeGestionVista>> VistaAsync(ActorDeGestion actor, Expediente expediente, CancellationToken cancelacion)
    {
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
        return Resultado.Exito(DocumentosDelExpediente.Aplicar(vista, expediente.TramiteCongelado, observaciones, hojaDeRuta) with
        {
            AccionesPermitidas = AccionesPermitidas(actor, expediente),
            Observacion = pendiente is null
                ? null
                : Expedientes.ServicioDeMisExpedientes.VistaDeObservacion(pendiente, expediente.TramiteCongelado, reloj.AhoraUtc,
                    await repositorio.SurteEfectoDeLaObservacionAsync(pendiente.Id, cancelacion))
                    with { RequisitosObservados = null }, // el contrato del personal no la declara
            PlazoSubsanacionDias = await repositorio.PlazoSubsanacionDiasAsync(cancelacion),
            Firma = EstadosFirmados.Contains(expediente.Estado) ? await FirmaVerificadaAsync(actor, expediente.Id, cancelacion) : null,
        });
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
            auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.FirmaAlteracionDetectada, ResultadoDeAuditoria.Fallo)
            {
                ActorUsuarioId = actor.Id,
                ActorRol = actor.Rol,
                EntidadTipo = EntidadFirma,
                EntidadId = firma.Id,
                Motivo = "documento_alterado",
            });
            await repositorio.GuardarCambiosAsync(cancelacion);
        }

        return new FirmaDeGestionVista(
            vigente.Firmante, firma.FirmadoEn, firma.Resultado, firma.Sha256, integro, verificacion?.Sha256Actual);
    }

    /// <summary>
    /// Acciones de la tabla de transiciones que la persona puede hacer ahora; quien atiende un área, solo en su área (el director
    /// en derivado y en atención, enmienda 19).
    /// </summary>
    private static List<string> AccionesPermitidas(ActorDeGestion actor, Expediente expediente)
    {
        if (TablaDeTransiciones.ExigeSuArea(expediente.Estado, actor.Rol) && actor.AreaId != expediente.AreaActualId)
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

    /// <summary>Aviso por correo al solicitante (FR-231): solo el número, sin el motivo; el detalle lo ve en su seguimiento.</summary>
    /// <summary>
    /// Avisa de la observación por correo y, con la notificación en la casilla, también por SMS si el solicitante tiene celular
    /// (enmienda 20, FR-249, FR-294). Los mensajes llevan el número y cuándo surte efecto, nunca el motivo.
    /// </summary>
    private void AvisarObservacion(ExpedienteParaGestion datos, CambioDeGestion cambio)
    {
        var parametros = new Dictionary<string, string> { ["numero"] = datos.Expediente.NumeroVisible };
        if (cambio.Notificacion is { } notificacion)
        {
            parametros["surte_efecto"] = CalendarioDeLima.HoraDeLima(notificacion.SurteEfectoEn)
                .ToString("dd/MM/yyyy H:mm", CultureInfo.InvariantCulture);
        }

        if (!string.IsNullOrWhiteSpace(datos.CorreoDelSolicitante))
        {
            bandeja.Encolar(CanalDeMensaje.Correo, PlantillasDeGestion.ExpedienteObservado, datos.CorreoDelSolicitante, parametros);
        }

        if (cambio.Notificacion is not null && !string.IsNullOrWhiteSpace(datos.CelularDelSolicitante))
        {
            bandeja.Encolar(CanalDeMensaje.Sms, PlantillasDeGestion.ExpedienteObservado, datos.CelularDelSolicitante, parametros);
        }
    }

    /// <summary>
    /// Constancia de notificación (FR-244, enmienda 20): emitida al depositar, con la fecha de efecto en su contenido y la
    /// notificación como referencia.
    /// </summary>
    private Constancia ConstanciaDeNotificacion(Expediente expediente, NotificacionDeCasilla notificacion)
        => Constancia.Emitir(contexto.InstitucionId, expediente.Id, new ContenidoDeConstancia(
            TipoDeConstancia.Notificacion, NumeroDeExpediente.Crear(expediente.Anio, expediente.Numero), notificacion.DepositadaEn,
            contexto.InstitucionId, expediente.TramiteCongelado.Nombre, null, codigos.Generar(), notificacion.SurteEfectoEn),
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
