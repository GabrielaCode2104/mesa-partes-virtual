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
/// lectura es el acuse de recibo automático (PA-12) y no cambia con las siguientes. Se depositan observaciones (enmienda 20) y la
/// respuesta del expediente (enmienda 23).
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

    /// <summary>Mensaje de correo de la bandeja de salida que avisa de esta notificación (enmienda 23, FR-306); nulo si no hubo.</summary>
    public Guid? MensajeCorreoId { get; private set; }

    /// <summary>Mensaje SMS de la bandeja de salida que avisa de esta notificación; nulo si el solicitante no tiene celular.</summary>
    public Guid? MensajeSmsId { get; private set; }

    /// <summary>Clave en el almacén del PDF entregable de la respuesta (T496, FR-316); nula si no tiene o es anterior a T496.</summary>
    public string? EntregableClaveObjeto { get; private set; }

    /// <summary>SHA-256 del PDF entregable, propia y distinta de la huella del original (T496, R-234).</summary>
    public string? EntregableSha256 { get; private set; }

    /// <summary>Anota el PDF entregable guardado, con su clave y su huella propia (T496).</summary>
    public void RegistrarEntregable(string claveObjeto, string sha256)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(claveObjeto);
        ArgumentException.ThrowIfNullOrWhiteSpace(sha256);
        EntregableClaveObjeto = claveObjeto;
        EntregableSha256 = sha256;
    }

    /// <summary>Anota los mensajes que avisan de la notificación, para leer su estado de la bandeja de salida (FR-306).</summary>
    public void RegistrarAvisos(Guid? mensajeCorreoId, Guid? mensajeSmsId)
    {
        MensajeCorreoId = mensajeCorreoId;
        MensajeSmsId = mensajeSmsId;
    }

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

    /// <summary>Días hábiles que tiene el administrado para confirmar la recepción de la respuesta (FR-251).</summary>
    public const int DiasHabilesParaConfirmar = 5;

    /// <summary>
    /// Deposita la respuesta del expediente con el documento firmado (enmienda 23, FR-248, FR-250, FR-251). El título lleva solo
    /// el número, nunca el resultado. El plazo para confirmar son cinco días hábiles contados desde que surte efecto, que es el
    /// día cero. Sin horario de atención o sin días hábiles responde el error de la calculadora.
    /// </summary>
    public static Resultado<NotificacionDeCasilla> DeRespuesta(
        Guid institucionId, Guid expedienteId, Guid casillaId, Guid adjuntoId, NumeroDeExpediente numero, DateTimeOffset depositadaEn,
        HorarioDeAtencion horario, IReadOnlySet<DateOnly> diasInhabiles)
    {
        var efecto = SurteEfecto(depositadaEn, horario, diasInhabiles);
        if (efecto.EsFallo)
        {
            return Resultado.Fallo<NotificacionDeCasilla>(efecto.Error!);
        }

        var confirmacion = CalculadoraDePlazos.Calcular(efecto.Valor, DiasHabilesParaConfirmar, horario, diasInhabiles);
        if (confirmacion.EsFallo)
        {
            return Resultado.Fallo<NotificacionDeCasilla>(confirmacion.Error!);
        }

        return Resultado.Exito(new NotificacionDeCasilla
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = institucionId,
            ExpedienteId = expedienteId,
            CasillaId = casillaId,
            Tipo = TipoDeNotificacion.Respuesta,
            Titulo = $"Respuesta del expediente {numero}",
            AdjuntoId = adjuntoId,
            DepositadaEn = depositadaEn,
            SurteEfectoEn = efecto.Valor,
            PlazoConfirmacionHasta = confirmacion.Valor.VenceEn,
        });
    }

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
