using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Plazos;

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
    public const string EnviadoAAprobacion = "enviado_a_aprobacion";
    public const string Archivado = "archivado";
    public const string PlazoSuspendido = "plazo_suspendido";
    public const string PlazoReanudado = "plazo_reanudado";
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

    // Movimientos de gestión del corte 4 (FR-229 a FR-240, FR-243, FR-263, FR-266). Esqueleto de T279: se implementan en T286.

    /// <summary>
    /// Mesa de partes verifica y deriva (FR-266, FR-235, FR-236): exige la lista conforme, deriva por defecto al siguiente paso
    /// sugerido y, si el destino es otro, exige el motivo del desvío. Escribe <c>verificado</c> y <c>derivado</c>.
    /// </summary>
    public Resultado<CambioDeGestion> VerificarYDerivar(
        ActorDeGestion actor, VerificacionDeRequisitos verificacion, Guid? areaDestinoId, Guid? personaDestinoId, string? indicacion,
        string? motivoDesvio, int secuencia, DateTimeOffset ahora)
        => throw new NotImplementedException("T286");

    /// <summary>
    /// Mesa de partes observa (FR-231, FR-243, FR-263): abre una observación con su plazo de subsanación, suspende el plazo de
    /// atención con los días hábiles completos que quedan y escribe <c>observado</c> y <c>plazo_suspendido</c>.
    /// </summary>
    public Resultado<CambioDeGestion> Observar(
        ActorDeGestion actor, string? motivo, IReadOnlyList<string> requisitosObservados, string relacion, int plazoSubsanacionDias,
        HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles, int secuencia, DateTimeOffset ahora)
        => throw new NotImplementedException("T286");

    /// <summary>
    /// El solicitante subsana en plazo (FR-231, FR-243): el expediente vuelve a revisión, el plazo se reanuda con los días que
    /// quedaban y se escriben <c>subsanado</c> y <c>plazo_reanudado</c>.
    /// </summary>
    public Resultado<CambioDeGestion> Subsanar(
        Guid solicitanteId, Observacion observacion, HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles, int secuencia,
        DateTimeOffset ahora)
        => throw new NotImplementedException("T286");

    /// <summary>Mesa de partes archiva como no presentado un expediente observado con la subsanación vencida (FR-231).</summary>
    public Resultado<CambioDeGestion> ArchivarComoNoPresentado(
        ActorDeGestion actor, string? motivo, Observacion observacion, int secuencia, DateTimeOffset ahora)
        => throw new NotImplementedException("T286");

    /// <summary>El responsable del área toma un expediente derivado a su área (o a él) y queda asignado.</summary>
    public Resultado<CambioDeGestion> Tomar(ActorDeGestion actor, int secuencia, DateTimeOffset ahora)
        => throw new NotImplementedException("T286");

    /// <summary>
    /// Devuelve al área anterior con motivo (FR-234): desde <c>derivado</c> o <c>en_atencion</c> vuelve al área de la última
    /// derivación según la hoja de ruta; desde <c>para_aprobacion</c> o <c>resuelto</c>, a la atención.
    /// </summary>
    public Resultado<CambioDeGestion> Devolver(
        ActorDeGestion actor, string? motivo, IReadOnlyList<Movimiento> hojaDeRuta, int secuencia, DateTimeOffset ahora)
        => throw new NotImplementedException("T286");

    /// <summary>La persona asignada envía a aprobación con el documento de respuesta adjunto (FR-239).</summary>
    public Resultado<CambioDeGestion> EnviarAAprobacion(
        ActorDeGestion actor, bool tieneDocumentoDeRespuesta, int secuencia, DateTimeOffset ahora)
        => throw new NotImplementedException("T286");
}
