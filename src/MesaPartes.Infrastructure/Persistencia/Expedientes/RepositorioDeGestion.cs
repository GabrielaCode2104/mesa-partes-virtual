using System.Globalization;
using MesaPartes.Application.Gestion;
using MesaPartes.Application.Presentacion;
using MesaPartes.Application.Tramites;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Notificaciones;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Tramites;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MesaPartes.Infrastructure.Persistencia.Expedientes;

/// <summary>
/// Persistencia de la gestión de expedientes (T289; FR-229 a FR-240, FR-237, RNF-18, RNF-22). Toda consulta pasa por el filtro
/// global de la institución activa y por RLS (principio II). Los datos personales se descifran al materializar, y en la bandeja
/// solo los de la página devuelta. Guardar aplica el control optimista por versión (R-207): si otra solicitud cambió el expediente
/// antes, no se guarda nada y la unidad de trabajo se descarta, auditorías incluidas.
/// </summary>
public sealed class RepositorioDeGestion(MesaPartesDbContext db) : IRepositorioDeGestion
{
    /// <summary>Expedientes por página de bandeja.</summary>
    public const int TamanoDePagina = 20;

    private const string TextoDeLaRelacion = "Relación con el estudiante verificada con los registros de la institución";

    private static readonly Dictionary<string, string> EtiquetasDeRol = new(StringComparer.Ordinal)
    {
        [Roles.MesaDePartes] = "Mesa de partes",
        [Roles.ResponsableDeArea] = "Responsable de área",
        [Roles.Director] = "Dirección",
        [Expediente.RolDelAdministrado] = "Administrado",
    };

    public async Task<ActorDeGestion?> ActorAsync(Guid usuarioId, string rol, CancellationToken cancelacion)
    {
        var perfil = await db.Set<PerfilPersonal>().AsNoTracking()
            .FirstOrDefaultAsync(p => p.UsuarioId == usuarioId && p.Rol == rol && p.Estado == EstadoDePerfil.Activo, cancelacion);
        if (perfil is null)
        {
            return null;
        }

        var dniIdx = await db.Set<Usuario>().AsNoTracking().Where(u => u.Id == usuarioId).Select(u => u.NormalizedUserName).SingleOrDefaultAsync(cancelacion);
        return new ActorDeGestion(usuarioId, rol, perfil.AreaId, dniIdx);
    }

    public async Task<IdentidadDelPersonal> IdentidadAsync(Guid usuarioId, string rol, Guid? areaId, CancellationToken cancelacion)
    {
        var nombres = await db.Set<Usuario>().AsNoTracking().Where(u => u.Id == usuarioId).Select(u => u.Nombres).SingleOrDefaultAsync(cancelacion);
        var area = areaId is { } id
            ? await db.Set<Area>().AsNoTracking().Where(a => a.Id == id).Select(a => a.Nombre).SingleOrDefaultAsync(cancelacion)
            : null;

        // FR-326: quien firma como director lleva el cargo «Director»; sin área propia figura la Dirección.
        var cargo = rol == Roles.Director ? "Director" : EtiquetasDeRol.GetValueOrDefault(rol, rol);
        return new IdentidadDelPersonal(nombres ?? string.Empty, cargo, area ?? EtiquetasDeRol.GetValueOrDefault(Roles.Director, "Dirección"));
    }

    public async Task<ExpedienteParaGestion?> ExpedienteAsync(Guid expedienteId, CancellationToken cancelacion)
    {
        var expediente = await db.Set<Expediente>().SingleOrDefaultAsync(e => e.Id == expedienteId, cancelacion);
        if (expediente is null)
        {
            return null;
        }

        var beneficiario = await db.Set<BeneficiarioDeExpediente>().AsNoTracking().SingleOrDefaultAsync(b => b.ExpedienteId == expedienteId, cancelacion);
        var solicitante = await db.Set<Usuario>().AsNoTracking().SingleOrDefaultAsync(u => u.Id == expediente.SolicitanteId, cancelacion);

        // Enmienda 20 (FR-294): la casilla activa del solicitante en la institución, donde se deposita la observación.
        var casilla = await db.Set<Casilla>().AsNoTracking()
            .Where(c => c.UsuarioId == expediente.SolicitanteId && c.Estado == Casilla.EstadoActiva)
            .Select(c => (Guid?)c.Id)
            .SingleOrDefaultAsync(cancelacion);
        return new ExpedienteParaGestion(
            expediente, solicitante?.NormalizedUserName, beneficiario?.DniIdx, beneficiario?.Relacion ?? RelacionConElBeneficiario.Propio,
            solicitante?.Correo, casilla,
            // Enmienda 30 (R-232): el celular de contacto no se verifica; solo uno verificado recibe el SMS.
            solicitante is { CelularVerificado: true } ? solicitante.Celular : null);
    }

    public async Task<IReadOnlyList<Movimiento>> HojaDeRutaAsync(Guid expedienteId, CancellationToken cancelacion)
        => await db.Set<Movimiento>().AsNoTracking().Where(m => m.ExpedienteId == expedienteId).OrderBy(m => m.Secuencia).ToListAsync(cancelacion);

    public Task<Observacion?> ObservacionPendienteAsync(Guid expedienteId, CancellationToken cancelacion)
        => db.Set<Observacion>()
            .Where(o => o.ExpedienteId == expedienteId && o.Estado == EstadoDeObservacion.Pendiente)
            .OrderByDescending(o => o.ObservadaEn)
            .FirstOrDefaultAsync(cancelacion);

    public Task<bool> TieneDocumentoDeRespuestaAsync(Guid expedienteId, CancellationToken cancelacion)
        => db.Set<Adjunto>().AnyAsync(a => a.ExpedienteId == expedienteId && a.Rol == RolDeAdjunto.Respuesta, cancelacion);

    public async Task<CupoDeAdjuntos> CupoDeInternosAsync(Guid expedienteId, CancellationToken cancelacion)
    {
        var tamanos = await db.Set<Adjunto>().AsNoTracking()
            .Where(a => a.ExpedienteId == expedienteId && a.Rol == RolDeAdjunto.Interno).Select(a => a.TamanoBytes).ToListAsync(cancelacion);
        return new CupoDeAdjuntos(tamanos.Count, tamanos.Sum());
    }

    public async Task<CupoDeAdjuntos> CupoDelExpedienteAsync(Guid expedienteId, CancellationToken cancelacion)
    {
        var tamanos = await db.Set<Adjunto>().AsNoTracking().Where(a => a.ExpedienteId == expedienteId).Select(a => a.TamanoBytes).ToListAsync(cancelacion);
        return new CupoDeAdjuntos(tamanos.Count, tamanos.Sum());
    }

    public async Task<IReadOnlyList<Adjunto>> AdjuntosDelExpedienteAsync(
        Guid expedienteId, IReadOnlyCollection<Guid> adjuntoIds, CancellationToken cancelacion)
    {
        var ids = adjuntoIds.ToList();
        return await db.Set<Adjunto>().AsNoTracking().Where(a => a.ExpedienteId == expedienteId && ids.Contains(a.Id)).ToListAsync(cancelacion);
    }

    public async Task<int> SiguienteSecuenciaAsync(Guid expedienteId, CancellationToken cancelacion)
        => (await db.Set<Movimiento>().Where(m => m.ExpedienteId == expedienteId).MaxAsync(m => (int?)m.Secuencia, cancelacion) ?? 0) + 1;

    public async Task<int> PlazoSubsanacionDiasAsync(CancellationToken cancelacion)
        => await db.Set<ConfiguracionDeTramitesInstitucion>().AsNoTracking().Select(c => (int?)c.PlazoSubsanacionDias).FirstOrDefaultAsync(cancelacion)
            ?? ConfiguracionDeTramites.PorDefecto.PlazoSubsanacionDias;

    public void Agregar(Movimiento movimiento) => db.Add(movimiento);

    public void Agregar(VerificacionDeRequisito verificacion) => db.Add(verificacion);

    public void Agregar(Observacion observacion) => db.Add(observacion);

    public void Agregar(Adjunto adjunto) => db.Add(adjunto);

    /// <summary>La notificación de la observación (enmienda 20); se guarda con la observación, en el mismo guardado.</summary>
    public void Agregar(NotificacionDeCasilla notificacion) => db.Add(notificacion);

    public void Agregar(Domain.Constancias.Constancia constancia) => db.Add(constancia);

    /// <summary>La firma de la decisión (FR-246, T303); se guarda con el movimiento y las auditorías, en el mismo guardado.</summary>
    public void Agregar(Domain.Firmas.Firma firma) => db.Add(firma);

    /// <summary>El último documento de respuesta adjuntado al expediente (el vigente, FR-234); nulo si no hay.</summary>
    public Task<Adjunto?> DocumentoDeRespuestaVigenteAsync(Guid expedienteId, CancellationToken cancelacion)
        => db.Set<Adjunto>().AsNoTracking()
            .Where(a => a.ExpedienteId == expedienteId && a.Rol == RolDeAdjunto.Respuesta)
            .OrderByDescending(a => a.SubidoEn).ThenByDescending(a => a.Id)
            .FirstOrDefaultAsync(cancelacion);

    /// <summary>
    /// La última firma del expediente con el motivo descifrado, quien firmó («nombre, Dirección») y el documento firmado; nula si
    /// nunca se firmó. Los identificadores son UUID v7, así que a igual hora desempata el más reciente.
    /// </summary>
    public async Task<string> NombreDeLaInstitucionAsync(CancellationToken cancelacion)
    {
        // La institución activa fija el filtro: nunca se lee el nombre de otra (principio II).
        var institucionId = db.InstitucionActual;
        return await db.Set<Domain.Instituciones.Institucion>().AsNoTracking()
            .Where(i => i.Id == institucionId).Select(i => i.Nombre).FirstAsync(cancelacion);
    }

    public async Task<FirmaVigente?> FirmaVigenteAsync(Guid expedienteId, CancellationToken cancelacion)
    {
        var firma = await db.Set<Domain.Firmas.Firma>().AsNoTracking()
            .Where(f => f.ExpedienteId == expedienteId)
            .OrderByDescending(f => f.FirmadoEn).ThenByDescending(f => f.Id)
            .FirstOrDefaultAsync(cancelacion);
        if (firma is null)
        {
            return null;
        }

        var documento = await db.Set<Adjunto>().AsNoTracking().SingleAsync(a => a.Id == firma.AdjuntoId, cancelacion);
        var firmante = await db.Set<Usuario>().AsNoTracking().SingleOrDefaultAsync(u => u.Id == firma.FirmanteId, cancelacion);
        return new FirmaVigente(firma, $"{firmante?.Nombres ?? string.Empty}, {EtiquetasDeRol[Roles.Director]}", documento);
    }

    public Task<DateTimeOffset?> SurteEfectoDeLaObservacionAsync(Guid observacionId, CancellationToken cancelacion)
        => db.Set<NotificacionDeCasilla>().AsNoTracking()
            .Where(n => n.ObservacionId == observacionId)
            .Select(n => (DateTimeOffset?)n.SurteEfectoEn)
            .SingleOrDefaultAsync(cancelacion);

    /// <summary>
    /// La notificación de la respuesta del expediente (enmienda 23, T444) con su constancia de notificación y el estado de los
    /// mensajes de sus avisos; nula si la respuesta no se notificó. Hay una sola por expediente (FR-307).
    /// </summary>
    public async Task<NotificacionDeRespuesta?> NotificacionDeRespuestaAsync(Guid expedienteId, CancellationToken cancelacion)
    {
        var notificacion = await db.Set<NotificacionDeCasilla>().AsNoTracking()
            .SingleOrDefaultAsync(n => n.ExpedienteId == expedienteId && n.Tipo == TipoDeNotificacion.Respuesta, cancelacion);
        if (notificacion is null)
        {
            return null;
        }

        var constancia = await db.Set<Domain.Constancias.Constancia>().AsNoTracking()
            .SingleAsync(c => c.Tipo == Domain.Constancias.TipoDeConstancia.Notificacion && c.ReferenciaId == notificacion.Id, cancelacion);
        var estados = await EstadoDeLosAvisos.LeerAsync(db, [notificacion.MensajeCorreoId, notificacion.MensajeSmsId], cancelacion);
        return new NotificacionDeRespuesta(
            notificacion, constancia, EstadoDeLosAvisos.De(estados, notificacion.MensajeCorreoId), EstadoDeLosAvisos.De(estados, notificacion.MensajeSmsId));
    }

    /// <summary>
    /// Otra solicitud ganó si la versión del expediente ya no es la leída (concurrencia de EF) o si ya escribió la misma secuencia
    /// de la hoja de ruta, la observación pendiente o la notificación de la respuesta (índices únicos; FR-307): la transacción de
    /// <c>SaveChanges</c> se revierte entera.
    /// </summary>
    public async Task<bool> GuardarCambiosAsync(CancellationToken cancelacion)
    {
        try
        {
            await db.SaveChangesAsync(cancelacion);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
        catch (DbUpdateException excepcion) when (excepcion.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: IndicesDeGestion.SecuenciaDeMovimiento or IndicesDeGestion.ObservacionPendienteUnica
                or NotificacionDeCasillaConfiguracion.RespuestaUnica,
        })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    public async Task<BandejaVista> BandejaAsync(FiltroDeBandeja filtro, int pagina, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(filtro);

        var estados = filtro.Estados.ToList();
        var consulta = db.Set<Expediente>().AsNoTracking().Where(e => estados.Contains(e.Estado) && e.SolicitanteId != filtro.ActorId);
        var seguimiento = filtro.Vista == ServicioDeGestion.VistaDeSeguimiento;
        if (seguimiento)
        {
            // Enmienda 32 (FR-315): lo que está en mi área o pasó por ella, o por mí; el filtro por institución lo aplica el contexto.
            var area = filtro.AreaId;
            var actorId = filtro.ActorId;
            consulta = consulta.Where(e =>
                (area != null && e.AreaActualId == area)
                || db.Set<Movimiento>().Any(m => m.ExpedienteId == e.Id
                    && ((area != null && (m.AreaOrigenId == area || m.AreaDestinoId == area)) || m.ActorId == actorId)));
        }
        else if (filtro.AreaId is { } areaDeLaBandeja)
        {
            consulta = consulta.Where(e => e.AreaActualId == areaDeLaBandeja);
        }

        // FR-240: ni como solicitante ni como beneficiaria, por el índice ciego del DNI.
        if (filtro.ActorDniIdx is { Length: > 0 } dniIdx)
        {
            consulta = consulta.Where(e =>
                !db.Set<Usuario>().Any(u => u.Id == e.SolicitanteId && u.NormalizedUserName == dniIdx)
                && !db.Set<BeneficiarioDeExpediente>().Any(b => b.ExpedienteId == e.Id && b.DniIdx == dniIdx));
        }

        var total = await consulta.CountAsync(cancelacion);
        var expedientes = await consulta
            .OrderBy(e => e.VenceEn == null).ThenBy(e => e.VenceEn).ThenBy(e => e.PresentadoEn).ThenBy(e => e.Id)
            .Skip((pagina - 1) * TamanoDePagina).Take(TamanoDePagina)
            .ToListAsync(cancelacion);

        var ids = expedientes.Select(e => e.Id).ToList();
        var beneficiarios = await db.Set<BeneficiarioDeExpediente>().AsNoTracking()
            .Where(b => ids.Contains(b.ExpedienteId)).ToDictionaryAsync(b => b.ExpedienteId, cancelacion);
        var observaciones = (await db.Set<Observacion>().AsNoTracking()
                .Where(o => ids.Contains(o.ExpedienteId) && o.Estado == EstadoDeObservacion.Pendiente).ToListAsync(cancelacion))
            .ToDictionary(o => o.ExpedienteId);
        var indicaciones = (await db.Set<Movimiento>().AsNoTracking()
                .Where(m => ids.Contains(m.ExpedienteId) && m.Accion == AccionDeMovimiento.Derivado).ToListAsync(cancelacion))
            .GroupBy(m => m.ExpedienteId)
            .ToDictionary(g => g.Key, g => g.MaxBy(m => m.Secuencia)!.Comentario);

        // Enmienda 32 (FR-295, FR-315): el seguimiento dice «Ahora en» con el nombre del área, nunca con su identificador.
        var areasActuales = new Dictionary<Guid, string>();
        if (seguimiento)
        {
            var areaIds = expedientes.Select(e => e.AreaActualId).Distinct().ToList();
            areasActuales = await db.Set<Area>().AsNoTracking().Where(a => areaIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Nombre, cancelacion);
        }

        var elementos = expedientes.Select(e =>
        {
            var observacion = observaciones.GetValueOrDefault(e.Id);
            var vencido = e.VenceEn is { } vence && ahora > vence;
            return new ElementoDeBandejaVista(
                e.Id, e.NumeroVisible, e.TramiteCongelado.Nombre, e.Estado, e.PresentadoEn, e.VenceEn, observacion?.PlazoSubsanacionHasta,
                observacion?.EstadoEn(ahora) == EstadoDeObservacion.Vencida,
                !vencido && e.PorVencerDesde is { } desde && ahora >= desde,
                vencido,
                indicaciones.GetValueOrDefault(e.Id),
                beneficiarios.TryGetValue(e.Id, out var b) ? $"{b.NombresEnClaro} ({DniParcial.Ocultar(b.DniEnClaro)})" : null,
                e.Version,
                areasActuales.GetValueOrDefault(e.AreaActualId));
        }).ToList();

        return new BandejaVista(elementos, total, pagina, null);
    }

    /// <summary>
    /// Áreas activas de la institución activa (filtro global y RLS), ordenadas por nombre con las reglas del español para que no
    /// dependa de la intercalación de la base («Área» va con la A).
    /// </summary>
    public async Task<IReadOnlyList<AreaDeGestionVista>> AreasActivasAsync(CancellationToken cancelacion)
    {
        var areas = await db.Set<Area>().AsNoTracking().Where(a => a.Activa)
            .Select(a => new AreaDeGestionVista(a.Id, a.Nombre)).ToListAsync(cancelacion);
        return [.. areas.OrderBy(a => a.Nombre, StringComparer.Create(CultureInfo.GetCultureInfo("es-PE"), ignoreCase: true))];
    }

    /// <summary>
    /// Áreas con un perfil activo de responsable de área o de director (enmienda 19, FR-293). Como <see cref="ActorAsync"/>, cuenta
    /// el perfil activo; el filtro de la institución activa lo pone el contexto.
    /// </summary>
    public async Task<IReadOnlySet<Guid>> AreasAtendidasAsync(CancellationToken cancelacion)
    {
        var areas = await db.Set<PerfilPersonal>().AsNoTracking()
            .Where(p => p.Estado == EstadoDePerfil.Activo && p.AreaId != null && (p.Rol == Roles.ResponsableDeArea || p.Rol == Roles.Director))
            .Select(p => p.AreaId!.Value)
            .Distinct()
            .ToListAsync(cancelacion);
        return areas.ToHashSet();
    }

    public async Task<IReadOnlyList<Observacion>> ObservacionesAsync(Guid expedienteId, CancellationToken cancelacion)
        => await db.Set<Observacion>().AsNoTracking()
            .Where(o => o.ExpedienteId == expedienteId).OrderBy(o => o.ObservadaEn).ThenBy(o => o.Id).ToListAsync(cancelacion);

    public async Task<ExpedienteDeGestionVista?> VistaAsync(Guid expedienteId, CancellationToken cancelacion)
    {
        var expediente = await db.Set<Expediente>().AsNoTracking().SingleOrDefaultAsync(e => e.Id == expedienteId, cancelacion);
        if (expediente is null)
        {
            return null;
        }

        var tramite = expediente.TramiteCongelado;
        var solicitante = await db.Set<Usuario>().AsNoTracking().SingleOrDefaultAsync(u => u.Id == expediente.SolicitanteId, cancelacion);
        var beneficiario = await db.Set<BeneficiarioDeExpediente>().AsNoTracking().SingleOrDefaultAsync(b => b.ExpedienteId == expedienteId, cancelacion);
        var movimientos = await HojaDeRutaAsync(expedienteId, cancelacion);
        var adjuntos = await db.Set<Adjunto>().AsNoTracking()
            .Where(a => a.ExpedienteId == expedienteId).OrderBy(a => a.SubidoEn).ThenBy(a => a.Id).ToListAsync(cancelacion);

        var areaIds = tramite.Ruta.Select(p => p.AreaId)
            .Concat(movimientos.SelectMany(m => new[] { m.AreaOrigenId, m.AreaDestinoId }).OfType<Guid>())
            .Distinct().ToList();
        var areas = await db.Set<Area>().AsNoTracking().Where(a => areaIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Nombre, cancelacion);
        var actorIds = movimientos.Select(m => m.ActorId).OfType<Guid>().Distinct().ToList();
        var actores = (await db.Set<Usuario>().AsNoTracking().Where(u => actorIds.Contains(u.Id)).ToListAsync(cancelacion))
            .ToDictionary(u => u.Id, u => u.Nombres ?? string.Empty);

        var relacion = beneficiario?.Relacion ?? RelacionConElBeneficiario.Propio;
        var ruta = tramite.Ruta.OrderBy(p => p.Orden).Select(p => new PasoDeRutaVista(
            p.AreaId, areas.GetValueOrDefault(p.AreaId, string.Empty), p.Accion,
            HojaDeRutaDeGestion.EstadoDelPaso(p.Orden, expediente.PasoRutaActual, expediente.Estado))).ToList();

        // Enmienda 32 (FR-314): el origen que se muestra es el real; los movimientos guardados no se tocan (FR-230).
        var origenes = HojaDeRutaDeGestion.OrigenesReales(movimientos, tramite.Ruta.OrderBy(p => p.Orden).FirstOrDefault()?.AreaId);
        var requisitos = VerificacionDeRequisitos.ClavesQueCorresponden(tramite, relacion).Select(clave =>
        {
            if (clave == ClaveDeVerificacion.RelacionEstudiante)
            {
                return new RequisitoAVerificarVista(clave, TextoDeLaRelacion, null);
            }

            var requisito = tramite.Requisitos.Single(r => r.Id.ToString() == clave);
            return new RequisitoAVerificarVista(clave, requisito.Texto, requisito.NombreDocumento);
        }).ToList();

        return new ExpedienteDeGestionVista(
            expediente.Id, expediente.NumeroVisible, tramite.Nombre, expediente.Estado, expediente.Version,
            new PersonaDeGestionVista(solicitante?.Nombres ?? string.Empty, DniParcial.Ocultar(solicitante?.Dni)),
            beneficiario is null
                ? new BeneficiarioDeGestionVista(solicitante?.Nombres ?? string.Empty, DniParcial.Ocultar(solicitante?.Dni), string.Empty, null, relacion)
                : new BeneficiarioDeGestionVista(
                    beneficiario.NombresEnClaro ?? string.Empty, DniParcial.Ocultar(beneficiario.DniEnClaro), beneficiario.Situacion,
                    beneficiario.Grado ?? beneficiario.AnioEgreso?.ToString(CultureInfo.InvariantCulture), relacion),
            expediente.PresentadoEn, expediente.VenceEn, expediente.PlazoSuspendido,
            expediente.PlazoSuspendido ? expediente.DiasRestantesSuspension : null,
            ruta, requisitos,
            [.. movimientos.Select((m, i) => new MovimientoDeGestionVista(
                m.Secuencia, m.Accion, m.OcurridoEn, Actor(m, actores),
                origenes[i] is { } origen ? areas.GetValueOrDefault(origen) : null,
                m.AreaDestinoId is { } destino ? areas.GetValueOrDefault(destino) : null,
                m.EstadoAnterior, m.EstadoNuevo ?? EstadoNuevoAnterior(m, expediente), m.Comentario, m.EsDesvio))],
            [.. adjuntos.Select(a => new AdjuntoVista(
                a.Id, a.Rol, a.RequisitoId, a.NombreOriginalEnClaro ?? string.Empty, a.TipoContenido, a.TamanoBytes, a.Sha256, a.SubidoEn))],
            []);
    }

    private static string Actor(Movimiento movimiento, Dictionary<Guid, string> actores)
        => movimiento.ActorId is { } id
            ? $"{actores.GetValueOrDefault(id, string.Empty)}, {EtiquetasDeRol.GetValueOrDefault(movimiento.ActorRol ?? string.Empty, movimiento.ActorRol ?? string.Empty)}"
            : "Sistema";

    /// <summary>Los movimientos anteriores al corte 4 no guardan el estado nuevo: se deduce de la acción.</summary>
    private static string EstadoNuevoAnterior(Movimiento movimiento, Expediente expediente) => movimiento.Accion switch
    {
        AccionDeMovimiento.Presentado => expediente.CostoCongelado.EsGratuito ? EstadoDeExpediente.EnRevision : EstadoDeExpediente.PendientePago,
        AccionDeMovimiento.PagoAprobado => EstadoDeExpediente.EnRevision,
        _ => expediente.Estado,
    };
}

/// <summary>DNI parcialmente oculto para el personal (FR-230): el primer dígito y los dos últimos, por ejemplo <c>4•••••78</c>.</summary>
internal static class DniParcial
{
    public static string Ocultar(string? dni)
        => dni is { Length: >= 3 } ? $"{dni[0]}{new string('•', dni.Length - 3)}{dni[^2..]}" : "•••";
}
