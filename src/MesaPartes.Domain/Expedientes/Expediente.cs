using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Firmas;
using MesaPartes.Domain.Notificaciones;
using MesaPartes.Domain.Plazos;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Domain.Expedientes;

/// <summary>Estados del expediente (FR-228; data-model.md, «Estados del expediente y transiciones permitidas»).</summary>
public static class EstadoDeExpediente
{
    public const string PendientePago = "pendiente_pago";
    public const string EnRevision = "en_revision";
    public const string Observado = "observado";
    public const string Derivado = "derivado";
    public const string EnAtencion = "en_atencion";
    public const string ParaAprobacion = "para_aprobacion";
    public const string Resuelto = "resuelto";
    public const string Notificado = "notificado";
    public const string Archivado = "archivado";

    /// <summary>Los nueve estados, en el orden de la tabla de transiciones.</summary>
    public static IReadOnlyList<string> Todos { get; } =
        [PendientePago, EnRevision, Observado, Derivado, EnAtencion, ParaAprobacion, Resuelto, Notificado, Archivado];
}

/// <summary>Acciones de la hoja de ruta (data-model.md <c>movimientos.accion</c>); el corte 2 escribe <c>presentado</c>, el 3 <c>pago_aprobado</c> y el 4 las de gestión.</summary>
public static class AccionDeMovimiento
{
    public const string Presentado = "presentado";
    public const string PagoAprobado = "pago_aprobado";
    public const string Verificado = "verificado";
    public const string Derivado = "derivado";
    public const string Tomado = "tomado";
    public const string Observado = "observado";
    public const string Subsanado = "subsanado";
    public const string Devuelto = "devuelto";

    /// <summary>El director pide un complemento a una oficina antes de firmar (enmienda 32, FR-312).</summary>
    public const string ComplementoSolicitado = "complemento_solicitado";

    /// <summary>Visto bueno de una oficina antes de derivar al siguiente paso, sin valor de firma (enmienda 32, FR-313).</summary>
    public const string VistoBuenoDado = "visto_bueno_dado";
    public const string EnviadoAAprobacion = "enviado_a_aprobacion";
    public const string Resuelto = "resuelto";
    public const string Notificado = "notificado";
    public const string Archivado = "archivado";
    public const string PlazoSuspendido = "plazo_suspendido";
    public const string PlazoReanudado = "plazo_reanudado";
}

/// <summary>Tipos de devolución que acepta el contrato (esquema <c>Devolucion</c>, enmienda 32, FR-312).</summary>
public static class TipoDeDevolucion
{
    public const string Correccion = "correccion";
    public const string Complemento = "complemento";
}

/// <summary>
/// Movimiento de la hoja de ruta (FR-230, R-207; data-model.md <c>movimientos.*</c>): de solo inserción, numerado por expediente
/// con <see cref="Secuencia"/>. <see cref="ActorId"/> es nulo cuando actúa el sistema; <see cref="Comentario"/> puede tener datos
/// personales y se cifra al guardarse.
/// </summary>
public sealed class Movimiento : IPerteneceAInstitucion
{
    public Guid Id { get; init; }

    public Guid InstitucionId { get; init; }

    public Guid ExpedienteId { get; init; }

    public int Secuencia { get; init; }

    public string Accion { get; init; } = string.Empty;

    public Guid? ActorId { get; init; }

    public string? ActorRol { get; init; }

    /// <summary>Comentario en claro; no se guarda así (Infrastructure lo cifra en <see cref="ComentarioCifrado"/>).</summary>
    public string? Comentario { get; init; }

    /// <summary>Comentario cifrado (T251).</summary>
    public byte[]? ComentarioCifrado { get; init; }

    public bool EsDesvio { get; init; }

    public DateTimeOffset OcurridoEn { get; init; }

    /// <summary>Área desde la que se movió el expediente (R-207); nula en los movimientos que no cambian de área.</summary>
    public Guid? AreaOrigenId { get; init; }

    /// <summary>Área a la que se movió el expediente (R-207); nula en los movimientos que no cambian de área.</summary>
    public Guid? AreaDestinoId { get; init; }

    /// <summary>Persona a la que se derivó, si se derivó a una persona (FR-229).</summary>
    public Guid? PersonaDestinoId { get; init; }

    /// <summary>Estado del expediente antes del movimiento (R-207).</summary>
    public string? EstadoAnterior { get; init; }

    /// <summary>Estado del expediente después del movimiento (R-207).</summary>
    public string? EstadoNuevo { get; init; }
}

/// <summary>Resultado de presentar: el expediente nuevo y su primer movimiento, que se guardan en la misma transacción.</summary>
public sealed record ExpedientePresentado(Expediente Expediente, Movimiento Movimiento);

/// <summary>Vencimiento que tenía guardado el expediente y el que le corresponde con la regla vigente (T361, FR-276).</summary>
public sealed record PlazoRecalculado(DateTimeOffset Anterior, DateTimeOffset Nuevo);

/// <summary>
/// Expediente: la solicitud presentada (FR-207, FR-210, FR-213, FR-253; data-model.md <c>expedientes.*</c>). En el corte 2 solo
/// nace; las transiciones de la hoja de ruta llegan en el corte 4.
/// </summary>
public sealed class Expediente : IPerteneceAInstitucion
{
    /// <summary>Rol con que el administrado figura en la hoja de ruta.</summary>
    public const string RolDelAdministrado = "administrado";

    private Expediente()
    {
    }

    public Guid Id { get; private set; }

    public Guid InstitucionId { get; private set; }

    public int Anio { get; private set; }

    public int Numero { get; private set; }

    public Guid TramiteId { get; private set; }

    public TramiteCongelado TramiteCongelado { get; private set; } = null!;

    public Dinero CostoCongelado { get; private set; }

    public Guid SolicitanteId { get; private set; }

    public string Estado { get; private set; } = string.Empty;

    public Guid AreaActualId { get; private set; }

    public Guid? PersonaAsignadaId { get; private set; }

    public int PasoRutaActual { get; private set; }

    public DateTimeOffset PresentadoEn { get; private set; }

    public DateTimeOffset? InicioPlazoEn { get; private set; }

    public DateTimeOffset? VenceEn { get; private set; }

    public DateTimeOffset? PorVencerDesde { get; private set; }

    public Guid ClaveSolicitud { get; private set; }

    /// <summary>
    /// Borrador del que salió el expediente (T371, enmienda 9, FR-285), sin clave foránea porque el borrador se borra al enviar.
    /// Nulo en los expedientes anteriores a la enmienda.
    /// </summary>
    public Guid? BorradorOrigenId { get; private set; }

    public int Version { get; private set; }

    /// <summary>Si el plazo de atención está suspendido por una observación (FR-243).</summary>
    public bool PlazoSuspendido { get; private set; }

    /// <summary>Días hábiles completos que quedaban al suspender; nulo si no está suspendido (R-208).</summary>
    public int? DiasRestantesSuspension { get; private set; }

    /// <summary>Número visible <c>AAAA-NNNNNN</c>.</summary>
    public string NumeroVisible => NumeroDeExpediente.Crear(Anio, Numero).ToString();

    /// <summary>Anota el borrador del que salió el expediente; se registra una sola vez, al presentar.</summary>
    public void RegistrarBorradorDeOrigen(Guid borradorId)
    {
        if (borradorId == Guid.Empty)
        {
            throw new ArgumentException("El borrador de origen no puede ser vacío.", nameof(borradorId));
        }

        if (BorradorOrigenId is not null)
        {
            throw new InvalidOperationException("El expediente ya tiene un borrador de origen.");
        }

        BorradorOrigenId = borradorId;
    }

    /// <summary>
    /// Presenta el expediente (FR-213): un trámite gratuito pasa a <c>en_revision</c> con el plazo corriendo desde la
    /// presentación; uno con costo queda en <c>pendiente_pago</c> sin plazo hasta que se apruebe el pago (PA-03). Empieza en el
    /// primer paso de la ruta congelada y escribe el movimiento <c>presentado</c> a nombre del solicitante. Si el plazo no se
    /// puede calcular (por ejemplo, sin horario de atención), devuelve el error de la calculadora.
    /// </summary>
    public static Resultado<ExpedientePresentado> Presentar(
        Guid institucionId, NumeroDeExpediente numero, TramiteCongelado tramite, Guid solicitanteId, Guid claveSolicitud,
        DateTimeOffset presentadoEn, HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles)
    {
        ArgumentNullException.ThrowIfNull(tramite);

        var primerPaso = tramite.Ruta.OrderBy(p => p.Orden).FirstOrDefault();
        var expediente = new Expediente
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = institucionId,
            Anio = numero.Anio,
            Numero = numero.Numero,
            TramiteId = tramite.TramiteId,
            TramiteCongelado = tramite,
            CostoCongelado = tramite.Costo,
            SolicitanteId = solicitanteId,
            AreaActualId = primerPaso?.AreaId ?? tramite.AreaId,
            PasoRutaActual = 1,
            PresentadoEn = presentadoEn,
            ClaveSolicitud = claveSolicitud,
            Version = 1,
        };

        if (tramite.Costo.EsGratuito)
        {
            var plazo = CalculadoraDePlazos.Calcular(presentadoEn, tramite.PlazoDiasHabiles, horario, diasInhabiles);
            if (plazo.EsFallo)
            {
                return Resultado.Fallo<ExpedientePresentado>(plazo.Error!);
            }

            expediente.Estado = EstadoDeExpediente.EnRevision;
            expediente.InicioPlazoEn = presentadoEn;
            expediente.VenceEn = plazo.Valor.VenceEn;
            expediente.PorVencerDesde = plazo.Valor.PorVencerDesde;
        }
        else
        {
            expediente.Estado = EstadoDeExpediente.PendientePago;
        }

        var movimiento = new Movimiento
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = institucionId,
            ExpedienteId = expediente.Id,
            Secuencia = 1,
            Accion = AccionDeMovimiento.Presentado,
            ActorId = solicitanteId,
            ActorRol = RolDelAdministrado,
            OcurridoEn = presentadoEn,
        };

        return Resultado.Exito(new ExpedientePresentado(expediente, movimiento));
    }

    /// <summary>
    /// Recalcula el vencimiento guardado con la regla vigente de días hábiles (T361, FR-276, R-223), desde el mismo inicio del
    /// plazo y con los días hábiles del trámite congelado. Solo aplica a expedientes con plazo en curso (en revisión, derivado,
    /// en atención o para aprobación); en cualquier otro caso, o si el vencimiento no cambia, devuelve nulo sin tocar nada. Si
    /// cambia, guarda el nuevo vencimiento y su aviso de «por vencer», sube la versión y devuelve la fecha anterior y la nueva.
    /// </summary>
    public Resultado<PlazoRecalculado?> RecalcularPlazo(HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles)
    {
        if (Estado is not (EstadoDeExpediente.EnRevision or EstadoDeExpediente.Derivado or EstadoDeExpediente.EnAtencion
                or EstadoDeExpediente.ParaAprobacion)
            || InicioPlazoEn is not { } inicio
            || VenceEn is not { } anterior)
        {
            return Resultado.Exito<PlazoRecalculado?>(null);
        }

        var plazo = CalculadoraDePlazos.Calcular(inicio, TramiteCongelado.PlazoDiasHabiles, horario, diasInhabiles);
        if (plazo.EsFallo)
        {
            return Resultado.Fallo<PlazoRecalculado?>(plazo.Error!);
        }

        if (plazo.Valor.VenceEn == anterior && plazo.Valor.PorVencerDesde == PorVencerDesde)
        {
            return Resultado.Exito<PlazoRecalculado?>(null);
        }

        VenceEn = plazo.Valor.VenceEn;
        PorVencerDesde = plazo.Valor.PorVencerDesde;
        Version++;
        return Resultado.Exito<PlazoRecalculado?>(new PlazoRecalculado(anterior, plazo.Valor.VenceEn));
    }

    /// <summary>Rol con que figura el sistema en la hoja de ruta cuando actúa sin persona (webhook, barrido).</summary>
    public const string RolDelSistema = "sistema";

    /// <summary>
    /// Pago aprobado por webhook (PA-03, FR-213; data-model.md, transición <c>pendiente_pago → en_revision</c>): el expediente pasa
    /// a revisión, el plazo corre desde la aprobación y se escribe el movimiento <c>pago_aprobado</c> a nombre del sistema con la
    /// <paramref name="secuencia"/> indicada. Si el expediente ya no espera pago (por ejemplo, archivado), no cambia y devuelve
    /// nulo: el pago se registra sin reabrirlo (FR-265).
    /// </summary>
    public Resultado<Movimiento?> RegistrarPagoAprobado(
        DateTimeOffset aprobadoEn, HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles, int secuencia)
    {
        if (Estado != EstadoDeExpediente.PendientePago)
        {
            return Resultado.Exito<Movimiento?>(null);
        }

        var plazo = CalculadoraDePlazos.Calcular(aprobadoEn, TramiteCongelado.PlazoDiasHabiles, horario, diasInhabiles);
        if (plazo.EsFallo)
        {
            return Resultado.Fallo<Movimiento?>(plazo.Error!);
        }

        Estado = EstadoDeExpediente.EnRevision;
        InicioPlazoEn = aprobadoEn;
        VenceEn = plazo.Valor.VenceEn;
        PorVencerDesde = plazo.Valor.PorVencerDesde;
        Version++;

        return Resultado.Exito<Movimiento?>(new Movimiento
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = InstitucionId,
            ExpedienteId = Id,
            Secuencia = secuencia,
            Accion = AccionDeMovimiento.PagoAprobado,
            ActorId = null,
            ActorRol = RolDelSistema,
            OcurridoEn = aprobadoEn,
        });
    }

    // Movimientos de gestión del corte 4 (FR-229 a FR-240, FR-243, FR-263, FR-266). Cada uno consulta la tabla de transiciones,
    // escribe la hoja de ruta con la secuencia recibida y sube la versión; si no corresponde, no cambia nada. La regla del propio
    // expediente (FR-240) la aplica Application antes de llamarlos, porque el expediente no conoce los DNI.

    /// <summary>Longitud mínima de un motivo (devolver, desvío, observar, archivar), igual que el contrato (<c>minLength: 3</c>).</summary>
    public const int LongitudMinimaDelMotivo = 3;

    /// <summary>
    /// Largo máximo, sobre el texto recortado, del comentario de la subsanación (<c>subsanarExpediente</c>), del motivo de la
    /// observación (<c>observarExpediente</c>), de la indicación y del motivo del desvío (<c>verificarYDerivar</c>) y del motivo
    /// de devolver y archivar (<c>ConMotivo</c>), igual que el <c>maxLength: 500</c> del contrato (enmiendas 13, 15 y 16).
    /// </summary>
    public const int LongitudMaximaDelComentario = 500;

    /// <summary>
    /// Verdadero mientras el paso en curso es el primero de la ruta y no es el de mesa de partes («Revisar requisitos»): el
    /// expediente nace con ese paso en curso y mesa de partes todavía no lo derivó a él (T517, FR-328).
    /// </summary>
    private bool PrimerPasoEsDeOtraOficina()
        => TramiteCongelado.Ruta.FirstOrDefault(p => p.Orden == PasoRutaActual) is { } actual
            && actual.Orden == TramiteCongelado.Ruta.Min(p => p.Orden)
            && actual.Accion != AccionDePaso.RevisarRequisitos;

    /// <summary>
    /// El paso al que sugiere derivar la verificación de mesa de partes (T517, FR-328): el primer paso de la ruta si no es el de mesa
    /// de partes, que ya está en curso, y si lo es, el paso siguiente.
    /// </summary>
    public PasoCongelado? PasoSugeridoDeMesaDePartes()
        => PrimerPasoEsDeOtraOficina()
            ? TramiteCongelado.Ruta.First(p => p.Orden == PasoRutaActual)
            : TramiteCongelado.Ruta.FirstOrDefault(p => p.Orden == PasoRutaActual + 1);

    /// <summary>
    /// Mesa de partes verifica y deriva (FR-266, FR-235, FR-236): exige la lista conforme, deriva por defecto al siguiente paso
    /// sugerido y, si el destino es otro, exige el motivo del desvío. Escribe <c>verificado</c> (con las filas de la lista) y
    /// <c>derivado</c>. Un desvío no avanza el paso sugerido.
    /// </summary>
    public Resultado<CambioDeGestion> VerificarYDerivar(
        ActorDeGestion actor, VerificacionDeRequisitos verificacion, Guid? areaDestinoId, Guid? personaDestinoId, string? indicacion,
        string? motivoDesvio, int secuencia, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(verificacion);

        if (!TablaDeTransiciones.Permite(Estado, AccionDeTransicion.VerificarYDerivar, actor.Rol))
        {
            return TransicionNoPermitida();
        }

        if (!verificacion.TodasConformes)
        {
            return Resultado.Fallo<CambioDeGestion>(ErrorDeDominio
                .Validacion("requisito_faltante", "Hay requisitos no conformes. Observe el expediente para que el administrado los corrija.")
                .ConExtensiones(new Dictionary<string, object> { ["noConformes"] = verificacion.NoConformes.ToArray() }));
        }

        var siguiente = PasoSugeridoDeMesaDePartes();
        var destino = areaDestinoId ?? siguiente?.AreaId;
        if (destino is not { } areaDestino)
        {
            return Invalido("Elija el área a la que deriva el expediente.");
        }

        var esDesvio = siguiente is null || areaDestino != siguiente.AreaId;
        if (esDesvio && !EsMotivoValido(motivoDesvio))
        {
            return Invalido("Explique por qué deriva a un área distinta de la ruta sugerida.");
        }

        // T394 (enmienda 16): el motivo del desvío respeta el maxLength del contrato antes de cambiar nada.
        if (esDesvio && ExcedeElLargoMaximo(motivoDesvio))
        {
            return Invalido($"El motivo del desvío puede tener hasta {LongitudMaximaDelComentario} caracteres. Acórtelo y vuelva a derivar.");
        }

        // T393 (enmienda 15): la indicación respeta el maxLength del contrato antes de cambiar nada.
        if (ExcedeElLargoMaximo(indicacion))
        {
            return Invalido($"La indicación puede tener hasta {LongitudMaximaDelComentario} caracteres. Acórtela y vuelva a derivar.");
        }

        var anterior = Estado;
        // T517 (FR-328): el origen de la primera derivación es mesa de partes, que es quien deriva. Cuando el primer paso de la ruta
        // es de otra oficina, el área actual ya es la de ese paso y no puede figurar como origen de su propia derivación.
        var areaOrigen = PrimerPasoEsDeOtraOficina() ? actor.AreaId ?? AreaActualId : AreaActualId;
        Estado = EstadoDeExpediente.Derivado;
        AreaActualId = areaDestino;
        PersonaAsignadaId = personaDestinoId;
        if (!esDesvio)
        {
            PasoRutaActual = siguiente!.Orden;
        }

        Version++;

        // La verificación no cambia el estado: su movimiento va de revisión a revisión y el cambio lo escribe la derivación.
        var verificado = NuevoMovimiento(AccionDeMovimiento.Verificado, actor.Id, actor.Rol, secuencia, ahora, anterior, estadoNuevo: anterior);
        var comentario = esDesvio
            ? string.Join('\n', new[] { motivoDesvio!.Trim(), indicacion?.Trim() }.Where(t => !string.IsNullOrEmpty(t)))
            : NuloSiVacio(indicacion);
        var derivado = NuevoMovimiento(AccionDeMovimiento.Derivado, actor.Id, actor.Rol, secuencia + 1, ahora, anterior,
            comentario: comentario, esDesvio: esDesvio, areaOrigenId: areaOrigen, areaDestinoId: areaDestino, personaDestinoId: personaDestinoId);

        return Resultado.Exito(new CambioDeGestion([verificado, derivado])
        {
            Verificaciones = [.. verificacion.Filas.Select(f => new VerificacionDeRequisito
            {
                Id = Guid.CreateVersion7(),
                InstitucionId = InstitucionId,
                MovimientoId = verificado.Id,
                RequisitoClave = f.Clave,
                Conforme = f.Conforme,
            })],
        });
    }

    /// <summary>
    /// Mesa de partes observa (FR-231, FR-243, FR-263): abre una observación con su plazo de subsanación, suspende el plazo de
    /// atención con los días hábiles completos que quedan y escribe <c>observado</c> y <c>plazo_suspendido</c>. Mientras está
    /// suspendido, el expediente no tiene vencimiento. Con la casilla del solicitante deposita además la notificación de la
    /// observación, y el plazo de subsanación corre desde que surte efecto (enmienda 20, FR-294).
    /// </summary>
    public Resultado<CambioDeGestion> Observar(
        ActorDeGestion actor, string? motivo, IReadOnlyList<string> requisitosObservados, string relacion, int plazoSubsanacionDias,
        HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles, int secuencia, DateTimeOffset ahora, Guid? casillaDelSolicitante = null)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(requisitosObservados);

        if (!TablaDeTransiciones.Permite(Estado, AccionDeTransicion.Observar, actor.Rol))
        {
            return TransicionNoPermitida();
        }

        if (!EsMotivoValido(motivo))
        {
            return Invalido("Escriba el motivo de la observación para que el administrado sepa qué corregir.");
        }

        // T393 (enmienda 15): el motivo respeta el maxLength del contrato antes de cambiar nada.
        if (ExcedeElLargoMaximo(motivo))
        {
            return Invalido($"El motivo de la observación puede tener hasta {LongitudMaximaDelComentario} caracteres. Acórtelo y vuelva a observar.");
        }

        var claves = VerificacionDeRequisitos.ClavesQueCorresponden(TramiteCongelado, relacion);
        if (requisitosObservados.Count == 0 || requisitosObservados.Any(r => !claves.Contains(r)))
        {
            return Invalido("Marque al menos uno de los requisitos de este expediente que deben corregirse.");
        }

        // Enmienda 20 (FR-250, FR-294, Ley 31736): el plazo de subsanación corre desde que la notificación surte efecto, el día cero.
        var efecto = NotificacionDeCasilla.SurteEfecto(ahora, horario, diasInhabiles);
        if (efecto.EsFallo)
        {
            return Resultado.Fallo<CambioDeGestion>(efecto.Error!);
        }

        var subsanacion = CalculadoraDePlazos.Calcular(efecto.Valor, plazoSubsanacionDias, horario, diasInhabiles);
        if (subsanacion.EsFallo)
        {
            return Resultado.Fallo<CambioDeGestion>(subsanacion.Error!);
        }

        var anterior = Estado;
        DiasRestantesSuspension = VenceEn is { } vence ? CalculadoraDePlazos.DiasHabilesRestantes(ahora, vence, horario, diasInhabiles) : 0;
        PlazoSuspendido = true;
        VenceEn = null;
        PorVencerDesde = null;
        Estado = EstadoDeExpediente.Observado;
        Version++;

        var observado = NuevoMovimiento(AccionDeMovimiento.Observado, actor.Id, actor.Rol, secuencia, ahora, anterior, comentario: motivo!.Trim());
        var suspendido = NuevoMovimiento(AccionDeMovimiento.PlazoSuspendido, actor.Id, actor.Rol, secuencia + 1, ahora, Estado);
        var observacion = Observacion.Abrir(
            InstitucionId, Id, observado.Id, motivo.Trim(), requisitosObservados, subsanacion.Valor.VenceEn, ahora);

        // Enmienda 20 (FR-294): la observación se deposita en la casilla del solicitante. El horario ya se validó arriba.
        var notificacion = casillaDelSolicitante is { } casilla
            ? NotificacionDeCasilla.DeObservacion(
                InstitucionId, Id, casilla, observacion.Id, NumeroDeExpediente.Crear(Anio, Numero), ahora, horario, diasInhabiles).Valor
            : null;

        return Resultado.Exito(new CambioDeGestion([observado, suspendido]) { Observacion = observacion, Notificacion = notificacion });
    }

    /// <summary>
    /// El solicitante subsana en plazo (FR-231, FR-243): el expediente vuelve a revisión, el plazo se reanuda desde la
    /// subsanación con los días que quedaban, la fecha de presentación no cambia y se escriben <c>subsanado</c> y
    /// <c>plazo_reanudado</c>. El comentario del solicitante, recortado, va en el movimiento <c>subsanado</c> (hasta 500 caracteres).
    /// </summary>
    public Resultado<CambioDeGestion> Subsanar(
        Guid solicitanteId, Observacion observacion, HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles, int secuencia,
        DateTimeOffset ahora, string? comentario = null, IReadOnlyList<Guid>? documentos = null)
    {
        ArgumentNullException.ThrowIfNull(observacion);

        if (solicitanteId != SolicitanteId)
        {
            return SinPermiso("Solo quien presentó el expediente puede subsanarlo.");
        }

        if (!TablaDeTransiciones.Permite(Estado, AccionDeTransicion.Subsanar, RolDelAdministrado) || observacion.ExpedienteId != Id)
        {
            return TransicionNoPermitida();
        }

        var estadoDeLaObservacion = observacion.EstadoEn(ahora);
        if (estadoDeLaObservacion == EstadoDeObservacion.Vencida)
        {
            return Resultado.Fallo<CambioDeGestion>(ErrorDeDominio.Conflicto(
                "transicion_no_permitida", "Venció el plazo para subsanar. Comuníquese con la mesa de partes de la institución."));
        }

        if (estadoDeLaObservacion != EstadoDeObservacion.Pendiente)
        {
            return TransicionNoPermitida();
        }

        // T391 (enmienda 13): el comentario que acepta el contrato queda en el movimiento subsanado, nunca se descarta.
        var comentarioLimpio = NuloSiVacio(comentario);
        if (comentarioLimpio is { Length: > LongitudMaximaDelComentario })
        {
            return Resultado.Fallo<CambioDeGestion>(ErrorDeDominio.Validacion(
                "validacion", $"El comentario puede tener hasta {LongitudMaximaDelComentario} caracteres. Acórtelo y vuelva a enviar la subsanación."));
        }

        var plazo = CalculadoraDePlazos.Calcular(ahora, DiasRestantesSuspension ?? 0, horario, diasInhabiles);
        if (plazo.EsFallo)
        {
            return Resultado.Fallo<CambioDeGestion>(plazo.Error!);
        }

        var anterior = Estado;
        Estado = EstadoDeExpediente.EnRevision;
        PlazoSuspendido = false;
        DiasRestantesSuspension = null;
        VenceEn = plazo.Valor.VenceEn;
        PorVencerDesde = plazo.Valor.PorVencerDesde;
        Version++;

        var subsanado = NuevoMovimiento(
            AccionDeMovimiento.Subsanado, solicitanteId, RolDelAdministrado, secuencia, ahora, anterior, EstadoDeExpediente.EnRevision,
            comentario: comentarioLimpio);
        observacion.MarcarSubsanada(ahora, subsanado.Id, documentos ?? []);

        return Resultado.Exito(new CambioDeGestion(
        [
            subsanado,
            NuevoMovimiento(AccionDeMovimiento.PlazoReanudado, solicitanteId, RolDelAdministrado, secuencia + 1, ahora, Estado),
        ]));
    }

    /// <summary>Mesa de partes archiva como no presentado un expediente observado con la subsanación vencida (FR-231).</summary>
    public Resultado<CambioDeGestion> ArchivarComoNoPresentado(
        ActorDeGestion actor, string? motivo, Observacion observacion, int secuencia, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(observacion);

        if (!TablaDeTransiciones.Permite(Estado, AccionDeTransicion.ArchivarNoPresentado, actor.Rol) || observacion.ExpedienteId != Id)
        {
            return TransicionNoPermitida();
        }

        if (!EsMotivoValido(motivo))
        {
            return Invalido("Escriba el motivo del archivo.");
        }

        // T394 (enmienda 16): el motivo respeta el maxLength del contrato antes de cambiar nada.
        if (ExcedeElLargoMaximo(motivo))
        {
            return Invalido($"El motivo del archivo puede tener hasta {LongitudMaximaDelComentario} caracteres. Acórtelo y vuelva a archivar.");
        }

        if (observacion.EstadoEn(ahora) != EstadoDeObservacion.Vencida)
        {
            return Resultado.Fallo<CambioDeGestion>(ErrorDeDominio.Conflicto(
                "transicion_no_permitida", "Solo se archiva como no presentado cuando venció el plazo para subsanar."));
        }

        var anterior = Estado;
        Estado = EstadoDeExpediente.Archivado;
        PlazoSuspendido = false;
        DiasRestantesSuspension = null;
        Version++;

        return Resultado.Exito(new CambioDeGestion(
        [
            NuevoMovimiento(AccionDeMovimiento.Archivado, actor.Id, actor.Rol, secuencia, ahora, anterior, comentario: motivo!.Trim()),
        ]));
    }

    /// <summary>Quien tomó el expediente tiene el paso de visto bueno: da su visto bueno y deriva al siguiente paso (FR-313).</summary>
    public Resultado<CambioDeGestion> DarVistoBuenoYDerivar(
        ActorDeGestion actor, Guid? areaDestinoId, string? motivoDesvio, string etiquetaDelVistoBueno, int secuencia, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(etiquetaDelVistoBueno);

        if (!TablaDeTransiciones.Permite(Estado, AccionDeTransicion.Derivar, actor.Rol))
        {
            return TransicionNoPermitida();
        }

        if (actor.AreaId != AreaActualId || PersonaAsignadaId != actor.Id)
        {
            return SinPermiso("Solo la persona que tomó el expediente da su visto bueno.");
        }

        // Enmienda 32 (FR-313): el visto bueno es de las áreas con un paso «Revisar y dar visto bueno» en la ruta.
        if (!TramiteCongelado.Ruta.Any(p => p.AreaId == AreaActualId && p.Accion == AccionDePaso.RevisarVistoBueno))
        {
            return TransicionNoPermitida();
        }

        var siguiente = TramiteCongelado.Ruta.FirstOrDefault(p => p.Orden == PasoRutaActual + 1);
        var destino = areaDestinoId ?? siguiente?.AreaId;
        if (destino is not { } areaDestino)
        {
            return Invalido("Elija el área a la que deriva el expediente.");
        }

        var esDesvio = siguiente is null || areaDestino != siguiente.AreaId;
        if (esDesvio && !EsMotivoValido(motivoDesvio))
        {
            return Invalido("Explique por qué deriva a un área distinta de la ruta sugerida.");
        }

        if (esDesvio && ExcedeElLargoMaximo(motivoDesvio))
        {
            return Invalido($"El motivo del desvío puede tener hasta {LongitudMaximaDelComentario} caracteres. Acórtelo y vuelva a derivar.");
        }

        var anterior = Estado;
        var areaOrigen = AreaActualId;
        Estado = EstadoDeExpediente.Derivado;
        AreaActualId = areaDestino;
        PersonaAsignadaId = null;
        if (!esDesvio)
        {
            PasoRutaActual = siguiente!.Orden;
        }

        Version++;

        // El visto bueno no cambia el estado: su movimiento va de atención a atención y el cambio lo escribe la derivación.
        var visto = NuevoMovimiento(AccionDeMovimiento.VistoBuenoDado, actor.Id, actor.Rol, secuencia, ahora, anterior,
            estadoNuevo: anterior, comentario: etiquetaDelVistoBueno.Trim(), areaOrigenId: areaOrigen);
        var derivado = NuevoMovimiento(AccionDeMovimiento.Derivado, actor.Id, actor.Rol, secuencia + 1, ahora, anterior,
            comentario: esDesvio ? motivoDesvio!.Trim() : null, esDesvio: esDesvio, areaOrigenId: areaOrigen, areaDestinoId: areaDestino);

        return Resultado.Exito(new CambioDeGestion([visto, derivado]));
    }

    /// <summary>El responsable del área toma un expediente derivado a su área (o a él, si se derivó a una persona) y queda asignado.</summary>
    public Resultado<CambioDeGestion> Tomar(ActorDeGestion actor, int secuencia, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (!TablaDeTransiciones.Permite(Estado, AccionDeTransicion.Tomar, actor.Rol))
        {
            return TransicionNoPermitida();
        }

        if (actor.AreaId != AreaActualId)
        {
            return SinPermiso("Este expediente está en otra área.");
        }

        if (PersonaAsignadaId is { } asignada && asignada != actor.Id)
        {
            return SinPermiso("Este expediente se derivó a otra persona de su área.");
        }

        var anterior = Estado;
        Estado = EstadoDeExpediente.EnAtencion;
        PersonaAsignadaId = actor.Id;
        Version++;

        return Resultado.Exito(new CambioDeGestion(
        [
            NuevoMovimiento(AccionDeMovimiento.Tomado, actor.Id, actor.Rol, secuencia, ahora, anterior, personaDestinoId: actor.Id),
        ]));
    }

    /// <summary>
    /// Devuelve al área anterior con motivo (FR-234): desde <c>derivado</c> o <c>en_atencion</c> vuelve al área de la última
    /// derivación a esta área según la hoja de ruta (a revisión si venía de mesa de partes y, si no, derivado a esa área, sin
    /// persona asignada); desde <c>para_aprobacion</c> o <c>resuelto</c>, a la atención de la misma persona.
    /// </summary>
    public Resultado<CambioDeGestion> Devolver(
        ActorDeGestion actor, string? motivo, IReadOnlyList<Movimiento> hojaDeRuta, int secuencia, DateTimeOffset ahora,
        string? tipo = null)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(hojaDeRuta);

        // Enmienda 32 (FR-312): la devolución es «correccion» (por omisión) o «complemento», que solo pide el director.
        if (tipo is not (null or TipoDeDevolucion.Correccion or TipoDeDevolucion.Complemento))
        {
            return Invalido("El tipo de devolución no es válido. Elija corrección o complemento.");
        }

        // Enmienda 32 (FR-318): firmada la respuesta no se devuelve; no cambia nada, ni el expediente ni la firma.
        if (Estado == EstadoDeExpediente.Resuelto)
        {
            return Resultado.Fallo<CambioDeGestion>(ErrorDeDominio.Conflicto(
                "respuesta_ya_firmada", "La respuesta ya está firmada y no puede devolverse. Recargue el expediente para ver su estado."));
        }

        if (tipo == TipoDeDevolucion.Complemento && actor.Rol != Roles.Director)
        {
            return SinPermiso("Solo el director pide un complemento antes de firmar.");
        }

        if (!TablaDeTransiciones.Permite(Estado, AccionDeTransicion.Devolver, actor.Rol))
        {
            return TransicionNoPermitida();
        }

        if (!EsMotivoValido(motivo))
        {
            return Invalido("Escriba el motivo de la devolución.");
        }

        // T394 (enmienda 16): el motivo respeta el maxLength del contrato antes de cambiar nada.
        if (ExcedeElLargoMaximo(motivo))
        {
            return Invalido($"El motivo de la devolución puede tener hasta {LongitudMaximaDelComentario} caracteres. Acórtelo y vuelva a devolver.");
        }

        if (TablaDeTransiciones.ExigeSuArea(Estado, actor.Rol) && actor.AreaId != AreaActualId)
        {
            return SinPermiso("Este expediente está en otra área.");
        }

        var anterior = Estado;
        var areaOrigen = AreaActualId;
        if (Estado is EstadoDeExpediente.Derivado or EstadoDeExpediente.EnAtencion)
        {
            var derivacion = hojaDeRuta
                .Where(m => m.Accion == AccionDeMovimiento.Derivado && m.AreaDestinoId == AreaActualId)
                .MaxBy(m => m.Secuencia);
            if (derivacion?.AreaOrigenId is not { } areaAnterior)
            {
                return TransicionNoPermitida();
            }

            Estado = derivacion.EstadoAnterior == EstadoDeExpediente.EnRevision ? EstadoDeExpediente.EnRevision : EstadoDeExpediente.Derivado;
            AreaActualId = areaAnterior;
            PersonaAsignadaId = null;
            if (!derivacion.EsDesvio)
            {
                PasoRutaActual = Math.Max(1, PasoRutaActual - 1);
            }
        }
        else
        {
            Estado = EstadoDeExpediente.EnAtencion;
        }

        Version++;

        return Resultado.Exito(new CambioDeGestion(
        [
            NuevoMovimiento(
                tipo == TipoDeDevolucion.Complemento ? AccionDeMovimiento.ComplementoSolicitado : AccionDeMovimiento.Devuelto,
                actor.Id, actor.Rol, secuencia, ahora, anterior,
                comentario: motivo!.Trim(), areaOrigenId: areaOrigen, areaDestinoId: AreaActualId),
        ]));
    }

    /// <summary>La persona asignada envía a aprobación con el documento de respuesta adjunto (FR-239).</summary>
    public Resultado<CambioDeGestion> EnviarAAprobacion(
        ActorDeGestion actor, bool tieneDocumentoDeRespuesta, int secuencia, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (!TablaDeTransiciones.Permite(Estado, AccionDeTransicion.EnviarAAprobacion, actor.Rol))
        {
            return TransicionNoPermitida();
        }

        if (actor.AreaId != AreaActualId || PersonaAsignadaId != actor.Id)
        {
            return SinPermiso("Solo la persona que tomó el expediente puede enviarlo a aprobación.");
        }

        // Enmienda 32 (FR-313): «Enviar a aprobación» solo existe en el área del paso «Aprobar y firmar».
        if (!TramiteCongelado.Ruta.Any(p => p.AreaId == AreaActualId && p.Accion == AccionDePaso.AprobarFirmar))
        {
            return TransicionNoPermitida();
        }

        if (!tieneDocumentoDeRespuesta)
        {
            return Resultado.Fallo<CambioDeGestion>(ErrorDeDominio.Validacion(
                "documento_de_respuesta_requerido", "Adjunte el documento de respuesta en PDF antes de enviarlo a aprobación."));
        }

        var anterior = Estado;
        Estado = EstadoDeExpediente.ParaAprobacion;
        Version++;

        return Resultado.Exito(new CambioDeGestion(
        [
            NuevoMovimiento(AccionDeMovimiento.EnviadoAAprobacion, actor.Id, actor.Rol, secuencia, ahora, anterior),
        ]));
    }

    /// <summary>
    /// El director aprueba o deniega y firma con firma electrónica simple (FR-246, FR-302, R-211): recalcula el SHA-256 del
    /// documento de respuesta vigente, deja la firma y el movimiento <c>resuelto</c> y no cambia el área ni la persona asignada.
    /// </summary>
    public Resultado<CambioDeGestion> Resolver(
        ActorDeGestion actor, string? resultado, string? motivo, DocumentoAFirmar? documento, int secuencia, DateTimeOffset ahora,
        DatosDelFirmante? firmante = null)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (!TablaDeTransiciones.Permite(Estado, AccionDeTransicion.Resolver, actor.Rol))
        {
            return TransicionNoPermitida();
        }

        if (resultado is not (ResultadoDeFirma.Aprobado or ResultadoDeFirma.Denegado))
        {
            return Invalido("Elija si aprueba o deniega el expediente.");
        }

        var motivoRecortado = NuloSiVacio(motivo);
        if (resultado == ResultadoDeFirma.Denegado && motivoRecortado is null)
        {
            return Invalido("Escriba el motivo de la denegación.");
        }

        // Ningún dato del contrato se descarta: el motivo solo se guarda al denegar.
        if (resultado == ResultadoDeFirma.Aprobado && motivoRecortado is not null)
        {
            return Invalido("El motivo solo se escribe al denegar. Bórrelo para aprobar.");
        }

        // Enmienda 16: el motivo respeta el maxLength del contrato antes de cambiar nada.
        if (ExcedeElLargoMaximo(motivoRecortado))
        {
            return Invalido($"El motivo de la denegación puede tener hasta {LongitudMaximaDelComentario} caracteres. Acórtelo y vuelva a firmar.");
        }

        if (documento is null)
        {
            return Resultado.Fallo<CambioDeGestion>(ErrorDeDominio.Validacion(
                "documento_de_respuesta_requerido", "Falta el documento de respuesta. Devuelva el expediente para que lo adjunten."));
        }

        var firma = Firma.Registrar(InstitucionId, Id, documento, actor.Id, resultado, motivoRecortado, ahora, firmante);

        // Enmienda 32 (FR-302, FR-303): firmada la respuesta el expediente vuelve a mesa de partes, el área del primer paso de la
        // ruta, solo para notificar; ya no queda con la persona que preparó la respuesta.
        var anterior = Estado;
        Estado = EstadoDeExpediente.Resuelto;
        AreaActualId = TramiteCongelado.Ruta.OrderBy(p => p.Orden).FirstOrDefault()?.AreaId ?? AreaActualId;
        PersonaAsignadaId = null;
        Version++;

        return Resultado.Exito(new CambioDeGestion(
        [
            NuevoMovimiento(AccionDeMovimiento.Resuelto, actor.Id, actor.Rol, secuencia, ahora, anterior, comentario: motivoRecortado),
        ])
        {
            Firma = firma,
        });
    }

    /// <summary>
    /// Notifica la respuesta firmada (FR-248, FR-250, FR-303): deposita en la casilla del solicitante la notificación de tipo
    /// <c>respuesta</c> con el documento de la firma vigente y deja el expediente notificado, con el movimiento <c>notificado</c>.
    /// </summary>
    /// <remarks>
    /// Notifica mesa de partes en cualquier área o el responsable del área actual (<c>sin_permiso</c> si es de otra área); el
    /// director no notifica (<c>transicion_no_permitida</c>). La huella del documento la comprueba Application antes de llamar,
    /// porque el expediente no lee el almacén (FR-304). No cambia el área ni la persona asignada.
    /// </remarks>
    public Resultado<CambioDeGestion> Notificar(
        ActorDeGestion actor, Firma firmaVigente, Guid casillaDelSolicitante, HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles,
        int secuencia, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(firmaVigente);

        if (firmaVigente.ExpedienteId != Id)
        {
            throw new ArgumentException("La firma es de otro expediente.", nameof(firmaVigente));
        }

        if (!TablaDeTransiciones.Permite(Estado, AccionDeTransicion.Notificar, actor.Rol))
        {
            return TransicionNoPermitida();
        }

        if (actor.Rol != Roles.MesaDePartes && actor.AreaId != AreaActualId)
        {
            return SinPermiso("Este expediente está en otra área.");
        }

        var notificacion = NotificacionDeCasilla.DeRespuesta(
            InstitucionId, Id, casillaDelSolicitante, firmaVigente.AdjuntoId, NumeroDeExpediente.Crear(Anio, Numero), ahora, horario, diasInhabiles);
        if (notificacion.EsFallo)
        {
            return Resultado.Fallo<CambioDeGestion>(notificacion.Error!);
        }

        var anterior = Estado;
        Estado = EstadoDeExpediente.Notificado;
        Version++;

        return Resultado.Exito(new CambioDeGestion(
        [
            NuevoMovimiento(AccionDeMovimiento.Notificado, actor.Id, actor.Rol, secuencia, ahora, anterior),
        ])
        {
            Notificacion = notificacion.Valor,
        });
    }

    /// <summary>
    /// Archiva un expediente notificado con motivo (FR-303): mesa de partes en cualquier área, o el responsable de área o el
    /// director del área actual (<c>sin_permiso</c> si es de otra). El motivo, recortado, va en el movimiento <c>archivado</c>.
    /// Un resuelto sin notificar no se archiva (<c>transicion_no_permitida</c>).
    /// </summary>
    public Resultado<CambioDeGestion> Archivar(ActorDeGestion actor, string? motivo, int secuencia, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (!TablaDeTransiciones.Permite(Estado, AccionDeTransicion.Archivar, actor.Rol))
        {
            return TransicionNoPermitida();
        }

        if (!EsMotivoValido(motivo))
        {
            return Invalido("Escriba el motivo del archivo.");
        }

        if (ExcedeElLargoMaximo(motivo))
        {
            return Invalido($"El motivo del archivo puede tener hasta {LongitudMaximaDelComentario} caracteres. Acórtelo y vuelva a archivar.");
        }

        if (actor.Rol != Roles.MesaDePartes && actor.AreaId != AreaActualId)
        {
            return SinPermiso("Este expediente está en otra área.");
        }

        var anterior = Estado;
        Estado = EstadoDeExpediente.Archivado;
        Version++;

        return Resultado.Exito(new CambioDeGestion(
        [
            NuevoMovimiento(AccionDeMovimiento.Archivado, actor.Id, actor.Rol, secuencia, ahora, anterior, comentario: motivo!.Trim()),
        ]));
    }

    /// <summary>Movimiento de la hoja de ruta de este expediente; el estado nuevo es el actual salvo que se indique otro.</summary>
    private Movimiento NuevoMovimiento(
        string accion, Guid? actorId, string actorRol, int secuencia, DateTimeOffset ahora, string estadoAnterior,
        string? estadoNuevo = null, string? comentario = null, bool esDesvio = false, Guid? areaOrigenId = null,
        Guid? areaDestinoId = null, Guid? personaDestinoId = null)
        => new()
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = InstitucionId,
            ExpedienteId = Id,
            Secuencia = secuencia,
            Accion = accion,
            ActorId = actorId,
            ActorRol = actorRol,
            Comentario = comentario,
            EsDesvio = esDesvio,
            OcurridoEn = ahora,
            AreaOrigenId = areaOrigenId,
            AreaDestinoId = areaDestinoId,
            PersonaDestinoId = personaDestinoId,
            EstadoAnterior = estadoAnterior,
            EstadoNuevo = estadoNuevo ?? Estado,
        };

    private static bool EsMotivoValido(string? motivo) => motivo is not null && motivo.Trim().Length >= LongitudMinimaDelMotivo;

    private static string? NuloSiVacio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static bool ExcedeElLargoMaximo(string? texto) => NuloSiVacio(texto) is { Length: > LongitudMaximaDelComentario };

    private static Resultado<CambioDeGestion> TransicionNoPermitida()
        => Resultado.Fallo<CambioDeGestion>(ErrorDeDominio.Conflicto(
            "transicion_no_permitida", "Esta acción no está permitida para el expediente en su estado actual. Recárguelo para ver cómo está ahora."));

    private static Resultado<CambioDeGestion> SinPermiso(string mensaje)
        => Resultado.Fallo<CambioDeGestion>(ErrorDeDominio.Prohibido("sin_permiso", mensaje));

    private static Resultado<CambioDeGestion> Invalido(string mensaje)
        => Resultado.Fallo<CambioDeGestion>(ErrorDeDominio.Validacion("validacion", mensaje));
}
