using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Notificaciones;
using static MesaPartes.Domain.Tests.Expedientes.EscenarioDeGestion;

namespace MesaPartes.Domain.Tests.Notificaciones;

/// <summary>
/// T405 (enmienda 20, FR-250, FR-294, PA-12; data-model.md <c>notificaciones_casilla.*</c>): la observación se deposita en la
/// casilla del solicitante como notificación de tipo <c>observacion</c>, sin el motivo en el título. Surte efecto en el instante del
/// depósito si es dentro del horario de un día hábil y, si no, a la apertura del siguiente día hábil. La primera lectura se guarda
/// una sola vez.
/// </summary>
/// <remarks>
/// Horario de lunes a viernes de 8:00 a 17:00 en Lima. Diciembre de 2026: el martes 8 y el miércoles 9 son feriados nacionales,
/// el viernes 11 es hábil, el sábado 12 y el domingo 13 no, y el lunes 14 es hábil.
/// </remarks>
public sealed class NotificacionDeCasillaTests
{
    private static readonly Guid Expediente = Guid.NewGuid();
    private static readonly Guid Casilla = Guid.NewGuid();
    private static readonly Guid Observacion = Guid.NewGuid();

    /// <summary>Instante en UTC de una hora de pared de Lima (UTC-5) de diciembre de 2026.</summary>
    private static DateTimeOffset Diciembre(int dia, int hora, int minuto = 0) => new(2026, 12, dia, hora + 5, minuto, 0, TimeSpan.Zero);

    private static NotificacionDeCasilla Depositar(DateTimeOffset cuando)
        => NotificacionDeCasilla.DeObservacion(
            Institucion, Expediente, Casilla, Observacion, NumeroDeExpediente.Crear(2026, 1), cuando, Horario, SinInhabiles).Valor;

    [Fact]
    public void La_observacion_se_deposita_como_notificacion_de_tipo_observacion_sin_el_motivo()
    {
        var notificacion = Depositar(Diciembre(14, 10));

        Assert.NotEqual(Guid.Empty, notificacion.Id);
        Assert.Equal(Institucion, notificacion.InstitucionId);
        Assert.Equal(Expediente, notificacion.ExpedienteId);
        Assert.Equal(Casilla, notificacion.CasillaId);
        Assert.Equal(Observacion, notificacion.ObservacionId);
        Assert.Null(notificacion.AdjuntoId);
        Assert.Equal(TipoDeNotificacion.Observacion, notificacion.Tipo);
        Assert.Equal("Observación del expediente 2026-000001", notificacion.Titulo);
        Assert.Equal(Diciembre(14, 10), notificacion.DepositadaEn);
        Assert.Null(notificacion.PrimeraLecturaEn);
        Assert.Null(notificacion.PlazoConfirmacionHasta);
        Assert.Equal(EstadoDeAviso.Pendiente, notificacion.AvisoCorreo);
        Assert.Equal(EstadoDeAviso.Pendiente, notificacion.AvisoSms);
    }

    [Theory]
    [InlineData(14, 10, 0, 14, 10, 0)] // lunes dentro del horario: surte efecto en el instante
    [InlineData(14, 16, 59, 14, 16, 59)] // un minuto antes del cierre
    [InlineData(14, 7, 0, 14, 8, 0)] // antes de la apertura: a la apertura del mismo día
    [InlineData(11, 18, 0, 14, 8, 0)] // viernes después del cierre: lunes a la apertura
    [InlineData(11, 17, 0, 14, 8, 0)] // viernes justo al cierre: ya no hay atención
    [InlineData(12, 10, 0, 14, 8, 0)] // sábado
    [InlineData(13, 10, 0, 14, 8, 0)] // domingo
    [InlineData(8, 10, 0, 10, 8, 0)] // martes 8, feriado, y miércoles 9, feriado: jueves 10 a la apertura
    public void Surte_efecto_en_el_instante_dentro_del_horario_habil_y_si_no_a_la_apertura_del_siguiente_dia_habil(
        int dia, int hora, int minuto, int diaDeEfecto, int horaDeEfecto, int minutoDeEfecto)
    {
        var notificacion = Depositar(Diciembre(dia, hora, minuto));

        Assert.Equal(Diciembre(dia, hora, minuto), notificacion.DepositadaEn);
        Assert.Equal(Diciembre(diaDeEfecto, horaDeEfecto, minutoDeEfecto), notificacion.SurteEfectoEn);
    }

    [Fact]
    public void Sin_horario_de_atencion_no_se_puede_depositar()
    {
        var sinHorario = Domain.Configuracion.HorarioDeAtencion.Crear([]).Valor;

        var resultado = NotificacionDeCasilla.DeObservacion(
            Institucion, Expediente, Casilla, Observacion, NumeroDeExpediente.Crear(2026, 1), Diciembre(14, 10), sinHorario, SinInhabiles);

        Assert.True(resultado.EsFallo);
        Assert.Equal("sin_horario_de_atencion", resultado.Error!.Codigo);
    }

    [Fact]
    public void La_primera_lectura_se_guarda_una_sola_vez()
    {
        var notificacion = Depositar(Diciembre(14, 10));

        Assert.True(notificacion.RegistrarLectura(Diciembre(14, 11)));
        Assert.False(notificacion.RegistrarLectura(Diciembre(15, 9)));

        Assert.Equal(Diciembre(14, 11), notificacion.PrimeraLecturaEn);
    }

    // T439 (enmienda 23, FR-248, FR-250, FR-251, FR-302, FR-303): la respuesta del expediente.

    private static readonly Guid Documento = Guid.NewGuid();

    private static NotificacionDeCasilla DepositarRespuesta(DateTimeOffset cuando)
        => NotificacionDeCasilla.DeRespuesta(
            Institucion, Expediente, Casilla, Documento, NumeroDeExpediente.Crear(2026, 7), cuando, Horario, SinInhabiles).Valor;

    [Fact]
    public void La_respuesta_se_deposita_con_el_documento_firmado_y_un_titulo_sin_el_resultado()
    {
        var notificacion = DepositarRespuesta(Diciembre(14, 10));

        Assert.NotEqual(Guid.Empty, notificacion.Id);
        Assert.Equal(Institucion, notificacion.InstitucionId);
        Assert.Equal(Expediente, notificacion.ExpedienteId);
        Assert.Equal(Casilla, notificacion.CasillaId);
        Assert.Equal(TipoDeNotificacion.Respuesta, notificacion.Tipo);
        Assert.Equal("Respuesta del expediente 2026-000007", notificacion.Titulo);
        Assert.DoesNotContain("aprob", notificacion.Titulo, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("deneg", notificacion.Titulo, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Documento, notificacion.AdjuntoId);
        Assert.Null(notificacion.ObservacionId);
        Assert.Equal(Diciembre(14, 10), notificacion.DepositadaEn);
        Assert.Null(notificacion.PrimeraLecturaEn);
    }

    [Theory]
    [InlineData(10, 10, 0, 10, 10, 0, 17)] // jueves 10 dentro del horario: surte efecto en el instante; cinco días hábiles hasta el jueves 17
    [InlineData(10, 18, 40, 11, 8, 0, 18)] // jueves 10 a las 18:40: surte efecto el viernes 11 a la apertura; hasta el viernes 18
    [InlineData(12, 10, 0, 14, 8, 0, 21)] // sábado 12: el lunes 14 a la apertura; hasta el lunes 21
    [InlineData(8, 10, 0, 10, 8, 0, 17)] // martes 8, feriado (y el miércoles 9 también): el jueves 10 a la apertura; hasta el jueves 17
    public void La_respuesta_surte_efecto_en_el_siguiente_momento_habil_y_el_plazo_para_confirmar_son_cinco_dias_habiles_desde_ahi(
        int dia, int hora, int minuto, int diaDeEfecto, int horaDeEfecto, int minutoDeEfecto, int diaDelPlazo)
    {
        var notificacion = DepositarRespuesta(Diciembre(dia, hora, minuto));

        Assert.Equal(Diciembre(dia, hora, minuto), notificacion.DepositadaEn);
        Assert.Equal(Diciembre(diaDeEfecto, horaDeEfecto, minutoDeEfecto), notificacion.SurteEfectoEn);
        Assert.Equal(Diciembre(diaDelPlazo, 17), notificacion.PlazoConfirmacionHasta);
    }

    [Fact]
    public void Sin_horario_de_atencion_no_se_deposita_la_respuesta()
    {
        var sinHorario = Domain.Configuracion.HorarioDeAtencion.Crear([]).Valor;

        var resultado = NotificacionDeCasilla.DeRespuesta(
            Institucion, Expediente, Casilla, Documento, NumeroDeExpediente.Crear(2026, 7), Diciembre(14, 10), sinHorario, SinInhabiles);

        Assert.True(resultado.EsFallo);
        Assert.Equal("sin_horario_de_atencion", resultado.Error!.Codigo);
    }

    [Fact]
    public void La_primera_lectura_de_la_respuesta_es_idempotente_y_no_cambia_el_plazo_para_confirmar()
    {
        var notificacion = DepositarRespuesta(Diciembre(14, 10));
        var plazo = notificacion.PlazoConfirmacionHasta;

        Assert.True(notificacion.RegistrarLectura(Diciembre(15, 9)));
        Assert.False(notificacion.RegistrarLectura(Diciembre(16, 9)));

        Assert.Equal(Diciembre(15, 9), notificacion.PrimeraLecturaEn);
        Assert.Equal(plazo, notificacion.PlazoConfirmacionHasta);
    }
}
