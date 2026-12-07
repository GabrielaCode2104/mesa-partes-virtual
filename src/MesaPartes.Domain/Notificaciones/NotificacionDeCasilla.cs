using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Plazos;

namespace MesaPartes.Domain.Notificaciones;

/// <summary>Tipos de notificación de la casilla (data-model.md <c>notificaciones_casilla.tipo</c>; enmienda 20).</summary>
public static class TipoDeNotificacion
{
    public const string Respuesta = "respuesta";
    public const string Aviso = "aviso";
    public const string Observacion = "observacion";
}

/// <summary>Estado de un aviso por correo o SMS (data-model.md <c>notificaciones_casilla.aviso_correo</c> y <c>aviso_sms</c>).</summary>
public static class EstadoDeAviso
{
    public const string Pendiente = "pendiente";
    public const string Enviado = "enviado";
    public const string Fallido = "fallido";
}

/// <summary>
/// Notificación depositada en la casilla del solicitante (FR-248 a FR-251, FR-294; data-model.md <c>notificaciones_casilla.*</c>).
/// Surte efecto en el instante del depósito si ocurre dentro del horario de atención de un día hábil y, si no, a primera hora del
/// siguiente día hábil (Ley 31736, FR-250), con el mismo siguiente momento hábil de <see cref="CalculadoraDePlazos"/>. La primera
/// lectura es el acuse de recibo automático (PA-12) y no cambia con las siguientes. Por ahora solo se depositan observaciones
/// (enmienda 20); la respuesta llega con el corte 5.
/// </summary>
public sealed class NotificacionDeCasilla : IPerteneceAInstitucion
{
    private NotificacionDeCasilla()
    {
    }

    public Guid Id { get; private set; }

    public Guid InstitucionId { get; private set; }

    public Guid ExpedienteId { get; private set; }

    public Guid CasillaId { get; private set; }

    public string Tipo { get; private set; } = string.Empty;

    public string Titulo { get; private set; } = string.Empty;

    public Guid? AdjuntoId { get; private set; }

    public Guid? ObservacionId { get; private set; }

    public DateTimeOffset DepositadaEn { get; private set; }

    public DateTimeOffset SurteEfectoEn { get; private set; }

    public DateTimeOffset? PrimeraLecturaEn { get; private set; }

    public DateTimeOffset? PlazoConfirmacionHasta { get; private set; }

    public string AvisoCorreo { get; private set; } = EstadoDeAviso.Pendiente;

    public string AvisoSms { get; private set; } = EstadoDeAviso.Pendiente;

    /// <summary>
    /// Deposita la observación en la casilla (enmienda 20, FR-294). El título lleva solo el número del expediente, nunca el motivo.
    /// Sin horario de atención o sin días hábiles responde el error de la calculadora.
    /// </summary>
    public static Resultado<NotificacionDeCasilla> DeObservacion(
        Guid institucionId, Guid expedienteId, Guid casillaId, Guid observacionId, NumeroDeExpediente numero, DateTimeOffset depositadaEn,
        HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles)
    {
        var efecto = SurteEfecto(depositadaEn, horario, diasInhabiles);
        if (efecto.EsFallo)
        {
            return Resultado.Fallo<NotificacionDeCasilla>(efecto.Error!);
        }

        return Resultado.Exito(new NotificacionDeCasilla
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = institucionId,
            ExpedienteId = expedienteId,
            CasillaId = casillaId,
            Tipo = TipoDeNotificacion.Observacion,
            Titulo = $"Observación del expediente {numero}",
            ObservacionId = observacionId,
            DepositadaEn = depositadaEn,
            SurteEfectoEn = efecto.Valor,
        });
    }

    /// <summary>Deposita la respuesta del expediente con el documento firmado (enmienda 23, FR-248, FR-250, FR-251).</summary>
    public static Resultado<NotificacionDeCasilla> DeRespuesta(
        Guid institucionId, Guid expedienteId, Guid casillaId, Guid adjuntoId, NumeroDeExpediente numero, DateTimeOffset depositadaEn,
        HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles)
        => throw new NotImplementedException();

    /// <summary>
    /// Cuándo surte efecto un depósito hecho en <paramref name="depositadaEn"/> (FR-250): el siguiente momento hábil, que es el
    /// inicio efectivo de un plazo de cero días.
    /// </summary>
    public static Resultado<DateTimeOffset> SurteEfecto(DateTimeOffset depositadaEn, HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles)
    {
        var plazo = CalculadoraDePlazos.Calcular(depositadaEn, 0, horario, diasInhabiles);
        return plazo.EsFallo ? Resultado.Fallo<DateTimeOffset>(plazo.Error!) : Resultado.Exito(plazo.Valor.InicioEfectivo);
    }

    /// <summary>Registra la primera lectura (acuse automático, PA-12). Verdadero solo la primera vez; las siguientes no la cambian.</summary>
    public bool RegistrarLectura(DateTimeOffset ahora)
    {
        if (PrimeraLecturaEn is not null)
        {
            return false;
        }

        PrimeraLecturaEn = ahora;
        return true;
    }
}
