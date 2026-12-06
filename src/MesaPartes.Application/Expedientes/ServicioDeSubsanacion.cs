using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Gestion;
using MesaPartes.Application.Presentacion;
using MesaPartes.Application.Puertos;
using MesaPartes.Application.Tramites;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Expedientes;

/// <summary>
/// Subsanación del administrado (T288; FR-215, FR-231, FR-243). Solo quien presentó el expediente sube los documentos corregidos y
/// subsana; para cualquier otra cuenta el expediente no existe. Los documentos corregidos valen para la observación pendiente en
/// que se subieron. Subsanar delega la transición en el expediente (vuelve a revisión y el plazo se reanuda), escribe la hoja de
/// ruta, audita y guarda con el control optimista por versión de la gestión: si otra solicitud cambió el expediente antes, no se
/// guarda nada y responde <c>conflicto_de_estado</c>.
/// </summary>
public sealed class ServicioDeSubsanacion(
    IRepositorioDeGestion repositorio,
    IMisExpedientes expedientes,
    IAlmacenDeDocumentos almacen,
    ICalendarioInstitucional calendario,
    IRegistroDeAuditoria auditoria,
    IContextoDeInstitucion contexto,
    IReloj reloj) : ISubsanacion
{
    private const string EntidadExpediente = "expediente";
    private const string EntidadAdjunto = "adjunto";

    private static readonly ErrorDeDominio NoExiste = ErrorDeDominio.NoEncontrado("no_encontrado", "El expediente no existe.");

    private static readonly ErrorDeDominio PlazoVencido = ErrorDeDominio.Conflicto(
        "transicion_no_permitida", "Venció el plazo para subsanar. Comuníquese con la mesa de partes de la institución.");

    private static readonly ErrorDeDominio SinDocumentos = ErrorDeDominio.Validacion(
        "validacion", "Adjunte al menos un documento corregido antes de enviar la subsanación.");

    private static readonly ErrorDeDominio DocumentoAjeno = ErrorDeDominio.Validacion(
        "validacion", "Algún documento no es una corrección de esta observación. Súbalo de nuevo y vuelva a enviar la subsanación.");

    public async Task<Resultado<AdjuntoVista>> SubirCorreccionAsync(
        Guid solicitanteId, Guid expedienteId, Guid? requisitoId, string? nombreOriginal, ReadOnlyMemory<byte> contenido,
        CancellationToken cancelacion)
    {
        var expediente = await DelSolicitanteAsync(solicitanteId, expedienteId, cancelacion);
        if (expediente is null)
        {
            return Resultado.Fallo<AdjuntoVista>(NoExiste);
        }

        var ahora = reloj.AhoraUtc;
        var observacion = expediente.Estado == EstadoDeExpediente.Observado
            ? await repositorio.ObservacionPendienteAsync(expediente.Id, cancelacion)
            : null;
        if (observacion is null || observacion.EstadoEn(ahora) != EstadoDeObservacion.Pendiente)
        {
            var error = observacion is null ? ErroresDelModuloDos.Obtener("transicion_no_permitida") : PlazoVencido;
            return Resultado.Fallo<AdjuntoVista>(await TransicionRechazadaAsync(solicitanteId, expediente.Id, error, cancelacion));
        }

        // Enmienda 19 (FR-292): el documento corrige un requisito observado que pide documento, o ninguno si no hay tales.
        var requisitoInvalido = RequisitoInvalido(expediente.TramiteCongelado, observacion, requisitoId);
        if (requisitoInvalido is not null)
        {
            return Resultado.Fallo<AdjuntoVista>(requisitoInvalido);
        }

        var documento = ReglasDeDocumentos.Validar(contenido.Span);
        var cupo = await repositorio.CupoDelExpedienteAsync(expediente.Id, cancelacion);
        Resultado aceptado = documento.EsFallo ? documento : ReglasDeDocumentos.ComprobarCupo(cupo.Archivos, cupo.Bytes, documento.Valor.Tamano);
        if (aceptado.EsFallo)
        {
            Auditar(CatalogoDeAcciones.AdjuntoRechazado, ResultadoDeAuditoria.Fallo, solicitanteId, EntidadExpediente, expediente.Id, aceptado.Error!.Codigo);
            await repositorio.GuardarCambiosAsync(cancelacion);
            return Resultado.Fallo<AdjuntoVista>(aceptado.Error!);
        }

        var adjunto = Adjunto.DeSubsanacion(contexto.InstitucionId, expediente.Id, requisitoId, nombreOriginal, documento.Valor, ahora);
        await almacen.GuardarAsync(contexto.InstitucionId, adjunto.Id, adjunto.ClaveObjeto, contenido, cancelacion);
        repositorio.Agregar(adjunto);
        Auditar(CatalogoDeAcciones.AdjuntoSubido, ResultadoDeAuditoria.Exito, solicitanteId, EntidadAdjunto, adjunto.Id);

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
            return Resultado.Fallo<AdjuntoVista>(await ConflictoAsync(solicitanteId, expediente.Id, cancelacion));
        }

        return Resultado.Exito(new AdjuntoVista(
            adjunto.Id, adjunto.Rol, adjunto.RequisitoId, adjunto.NombreOriginalEnClaro!, adjunto.TipoContenido, adjunto.TamanoBytes, adjunto.Sha256, adjunto.SubidoEn));
    }

    public async Task<Resultado<ExpedienteDelAdministradoVista>> SubsanarAsync(
        Guid solicitanteId, Guid expedienteId, IReadOnlyList<Guid> adjuntoIds, string? comentario, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(adjuntoIds);
        var expediente = await DelSolicitanteAsync(solicitanteId, expedienteId, cancelacion);
        if (expediente is null)
        {
            return Resultado.Fallo<ExpedienteDelAdministradoVista>(NoExiste);
        }

        var observacion = expediente.Estado == EstadoDeExpediente.Observado
            ? await repositorio.ObservacionPendienteAsync(expediente.Id, cancelacion)
            : null;
        if (observacion is null)
        {
            return Resultado.Fallo<ExpedienteDelAdministradoVista>(await TransicionRechazadaAsync(
                solicitanteId, expediente.Id, ErroresDelModuloDos.Obtener("transicion_no_permitida"), cancelacion));
        }

        var ahora = reloj.AhoraUtc;
        if (observacion.EstadoEn(ahora) == EstadoDeObservacion.Pendiente)
        {
            var documentos = await DocumentosValidosAsync(expediente.Id, observacion, adjuntoIds, cancelacion);
            if (documentos is not null)
            {
                return Resultado.Fallo<ExpedienteDelAdministradoVista>(documentos);
            }
        }

        var secuencia = await repositorio.SiguienteSecuenciaAsync(expediente.Id, cancelacion);
        var calendarioDeLaInstitucion = await calendario.ObtenerAsync(cancelacion);
        var cambio = expediente.Subsanar(
            solicitanteId, observacion, calendarioDeLaInstitucion.Horario, calendarioDeLaInstitucion.DiasInhabiles, secuencia, ahora, comentario,
            [.. adjuntoIds.Distinct()]);
        if (cambio.EsFallo)
        {
            return Resultado.Fallo<ExpedienteDelAdministradoVista>(cambio.Error!.Codigo == "transicion_no_permitida"
                ? await TransicionRechazadaAsync(solicitanteId, expediente.Id, cambio.Error, cancelacion)
                : cambio.Error);
        }

        foreach (var movimiento in cambio.Valor.Movimientos)
        {
            repositorio.Agregar(movimiento);
        }

        Auditar(CatalogoDeAcciones.ExpedienteSubsanado, ResultadoDeAuditoria.Exito, solicitanteId, EntidadExpediente, expediente.Id);
        if (!await repositorio.GuardarCambiosAsync(cancelacion))
        {
            return Resultado.Fallo<ExpedienteDelAdministradoVista>(await ConflictoAsync(solicitanteId, expediente.Id, cancelacion));
        }

        return await expedientes.ObtenerAsync(solicitanteId, expediente.Id, cancelacion);
    }

    /// <summary>
    /// Al menos un documento, y todos subidos al expediente como corrección después de abrirse la observación pendiente; nulo si
    /// están bien.
    /// </summary>
    private async Task<ErrorDeDominio?> DocumentosValidosAsync(
        Guid expedienteId, Observacion observacion, IReadOnlyList<Guid> adjuntoIds, CancellationToken cancelacion)
    {
        var pedidos = adjuntoIds.Distinct().ToList();
        if (pedidos.Count == 0)
        {
            return SinDocumentos;
        }

        var encontrados = await repositorio.AdjuntosDelExpedienteAsync(expedienteId, pedidos, cancelacion);
        var validos = encontrados.Count(a => a.Rol == RolDeAdjunto.Subsanacion && a.SubidoEn >= observacion.ObservadaEn);
        return validos == pedidos.Count ? null : DocumentoAjeno;
    }

    /// <summary>
    /// Nulo si el requisito sirve (enmienda 19, FR-292): con requisitos observados que piden documento, debe ser uno de ellos; sin
    /// ellos (por ejemplo, solo la relación con el estudiante), el documento va sin requisito.
    /// </summary>
    private static ErrorDeDominio? RequisitoInvalido(TramiteCongelado tramite, Observacion observacion, Guid? requisitoId)
    {
        var conDocumento = tramite.Requisitos
            .Where(r => r.NombreDocumento is not null && observacion.RequisitosObservados.Contains(r.Id.ToString()))
            .Select(r => r.Id)
            .ToList();
        if (conDocumento.Count == 0)
        {
            return requisitoId is null ? null : RequisitoNoObservado;
        }

        return requisitoId is { } id && conDocumento.Contains(id) ? null : requisitoId is null ? SinRequisito : RequisitoNoObservado;
    }

    private static readonly ErrorDeDominio SinRequisito = ErrorDeDominio.Validacion(
        "validacion", "Indique a qué requisito observado corresponde el documento corregido.");

    private static readonly ErrorDeDominio RequisitoNoObservado = ErrorDeDominio.Validacion(
        "validacion", "Ese requisito no está observado o no pide documento. Elija uno de los requisitos observados.");

    /// <summary>El expediente con seguimiento de cambios, solo si lo presentó esta cuenta.</summary>
    private async Task<Expediente?> DelSolicitanteAsync(Guid solicitanteId, Guid expedienteId, CancellationToken cancelacion)
    {
        var datos = await repositorio.ExpedienteAsync(expedienteId, cancelacion);
        return datos?.Expediente.SolicitanteId == solicitanteId ? datos.Expediente : null;
    }

    private async Task<ErrorDeDominio> TransicionRechazadaAsync(Guid solicitanteId, Guid expedienteId, ErrorDeDominio error, CancellationToken cancelacion)
    {
        Auditar(CatalogoDeAcciones.ExpedienteTransicionRechazada, ResultadoDeAuditoria.Fallo, solicitanteId, EntidadExpediente, expedienteId, error.Codigo);
        await repositorio.GuardarCambiosAsync(cancelacion);
        return error;
    }

    private async Task<ErrorDeDominio> ConflictoAsync(Guid solicitanteId, Guid expedienteId, CancellationToken cancelacion)
    {
        Auditar(CatalogoDeAcciones.ExpedienteConflictoDeEstado, ResultadoDeAuditoria.Fallo, solicitanteId, EntidadExpediente, expedienteId);
        await repositorio.GuardarCambiosAsync(cancelacion);
        return ErroresDelModuloDos.Obtener("conflicto_de_estado");
    }

    private void Auditar(string accion, string resultado, Guid solicitanteId, string entidadTipo, Guid entidadId, string? motivo = null)
        => auditoria.Registrar(new SolicitudDeAuditoria(accion, resultado)
        {
            ActorUsuarioId = solicitanteId,
            ActorRol = Roles.Administrado,
            EntidadTipo = entidadTipo,
            EntidadId = entidadId,
            Motivo = motivo,
        });
}
