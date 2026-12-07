using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Plazos;
using static MesaPartes.Domain.Tests.Expedientes.EscenarioDeGestion;

namespace MesaPartes.Domain.Tests.Expedientes;

/// <summary>
/// T279 (FR-231, FR-243, FR-263, R-208; data-model.md <c>observaciones.*</c>): observar suspende el plazo con los días hábiles
/// completos que quedan, abre una observación con su plazo de subsanación y escribe la suspensión en la hoja de ruta; subsanar
/// reanuda con esos días desde la subsanación y conserva la fecha de presentación. Puede haber varias observaciones, una
/// pendiente a la vez. Con la subsanación vencida, mesa de partes archiva como no presentado.
/// </summary>
/// <remarks>
/// Calendario: presentado el martes 01/09 a las 10:00 con 10 días hábiles, vence el martes 15/09 a las 17:00. Observado el
/// jueves 03/09 a las 10:00 quedan 8 días (4, 7, 8, 9, 10, 11, 14 y 15) y la subsanación de 2 días vence el lunes 07/09 a las
/// 17:00. Subsanado el lunes 07/09 a las 9:00, los 8 días corren desde el 8 y vence el jueves 17/09 a las 17:00.
/// </remarks>
public class ObservacionYSubsanacionTests
{
    private const int DiasParaSubsanar = 2;

    private static CambioDeGestion Observar(Expediente expediente, DateTimeOffset cuando, int secuencia = 2, string motivo = "La solicitud no está firmada.")
        => expediente.Observar(Mesa(), motivo, [Clave(expediente, 0)], RelacionConElBeneficiario.Propio, DiasParaSubsanar, Horario,
            SinInhabiles, secuencia, cuando).Valor;

    [Fact]
    public void Los_dias_habiles_restantes_no_cuentan_el_dia_del_instante_y_si_el_del_vencimiento()
    {
        Assert.Equal(8, CalculadoraDePlazos.DiasHabilesRestantes(Lima(3, 10), Lima(15, 17), Horario, SinInhabiles));
        Assert.Equal(1, CalculadoraDePlazos.DiasHabilesRestantes(Lima(14, 16), Lima(15, 17), Horario, SinInhabiles));
        Assert.Equal(0, CalculadoraDePlazos.DiasHabilesRestantes(Lima(15, 10), Lima(15, 17), Horario, SinInhabiles));
        Assert.Equal(0, CalculadoraDePlazos.DiasHabilesRestantes(Lima(16, 10), Lima(15, 17), Horario, SinInhabiles));
        Assert.Equal(7, CalculadoraDePlazos.DiasHabilesRestantes(Lima(3, 10), Lima(15, 17), Horario, new HashSet<DateOnly> { new(2026, 9, 10) }));
    }

    [Fact]
    public void Observar_suspende_el_plazo_con_los_dias_que_quedan_y_abre_la_observacion_con_su_plazo()
    {
        var expediente = Presentar();
        var mesa = Mesa();

        var cambio = expediente.Observar(mesa, "La solicitud no está firmada.", [Clave(expediente, 0)], RelacionConElBeneficiario.Propio,
            DiasParaSubsanar, Horario, SinInhabiles, 2, Lima(3, 10));

        Assert.True(cambio.EsExito);
        Assert.Equal(EstadoDeExpediente.Observado, expediente.Estado);
        Assert.True(expediente.PlazoSuspendido);
        Assert.Equal(8, expediente.DiasRestantesSuspension);
        Assert.Null(expediente.VenceEn);
        Assert.Null(expediente.PorVencerDesde);
        Assert.Equal(2, expediente.Version);

        var observacion = cambio.Valor.Observacion!;
        Assert.Equal(expediente.Id, observacion.ExpedienteId);
        Assert.Equal(Institucion, observacion.InstitucionId);
        Assert.Equal("La solicitud no está firmada.", observacion.Motivo);
        Assert.Equal([Clave(expediente, 0)], observacion.RequisitosObservados);
        Assert.Equal(Lima(7, 17), observacion.PlazoSubsanacionHasta);
        Assert.Equal(EstadoDeObservacion.Pendiente, observacion.Estado);
        Assert.Equal(Lima(3, 10), observacion.ObservadaEn);

        Assert.Equal(
            [AccionDeMovimiento.Observado, AccionDeMovimiento.PlazoSuspendido],
            cambio.Valor.Movimientos.Select(m => m.Accion));
        Assert.Equal([2, 3], cambio.Valor.Movimientos.Select(m => m.Secuencia));
        Assert.Equal("La solicitud no está firmada.", cambio.Valor.Movimientos[0].Comentario);
        Assert.Equal(cambio.Valor.Movimientos[0].Id, observacion.MovimientoId);
        Assert.All(cambio.Valor.Movimientos, m => Assert.Equal(mesa.Id, m.ActorId));
    }

    // ---------- enmienda 20 (T405, FR-250, FR-294): la observación se notifica en la casilla ----------

    /// <summary>Instante en UTC de una hora de pared de Lima (UTC-5) de diciembre de 2026.</summary>
    private static DateTimeOffset Diciembre(int dia, int hora) => new(2026, 12, dia, hora + 5, 0, 0, TimeSpan.Zero);

    private static CambioDeGestion ObservarConCasilla(Expediente expediente, DateTimeOffset cuando, Guid casilla)
        => expediente.Observar(Mesa(), "La solicitud no está firmada.", [Clave(expediente, 0)], RelacionConElBeneficiario.Propio,
            DiasParaSubsanar, Horario, SinInhabiles, 2, cuando, casilla).Valor;

    [Fact]
    public void Observar_despues_del_cierre_deposita_la_notificacion_que_surte_efecto_el_lunes_y_el_plazo_corre_desde_entonces()
    {
        var expediente = Presentar();
        var casilla = Guid.NewGuid();

        // Viernes 11/12/2026 a las 18:00: surte efecto el lunes 14 a las 8:00 (día cero) y los 2 días son el 15 y el 16.
        var cambio = ObservarConCasilla(expediente, Diciembre(11, 18), casilla);

        var observacion = cambio.Observacion!;
        var notificacion = cambio.Notificacion!;
        Assert.Equal(observacion.Id, notificacion.ObservacionId);
        Assert.Equal(casilla, notificacion.CasillaId);
        Assert.Equal(expediente.Id, notificacion.ExpedienteId);
        Assert.Equal(Institucion, notificacion.InstitucionId);
        Assert.Equal(Diciembre(11, 18), notificacion.DepositadaEn);
        Assert.Equal(Diciembre(14, 8), notificacion.SurteEfectoEn);
        Assert.Equal(Diciembre(16, 17), observacion.PlazoSubsanacionHasta);
        Assert.Equal(Diciembre(11, 18), observacion.ObservadaEn);
    }

    [Fact]
    public void Observar_dentro_del_horario_surte_efecto_en_el_instante()
    {
        var expediente = Presentar();

        var cambio = ObservarConCasilla(expediente, Diciembre(14, 10), Guid.NewGuid());

        Assert.Equal(Diciembre(14, 10), cambio.Notificacion!.SurteEfectoEn);
        Assert.Equal(Diciembre(16, 17), cambio.Observacion!.PlazoSubsanacionHasta);
    }

    [Fact]
    public void Observar_sin_la_casilla_del_solicitante_no_deposita_notificacion()
    {
        var cambio = Observar(Presentar(), Lima(3, 10));

        Assert.Null(cambio.Notificacion);
        Assert.Equal(Lima(7, 17), cambio.Observacion!.PlazoSubsanacionHasta);
    }

    [Theory]
    [InlineData("")]
    [InlineData("no")]
    public void Observar_exige_motivo(string motivo)
    {
        var expediente = Presentar();

        var cambio = expediente.Observar(Mesa(), motivo, [Clave(expediente, 0)], RelacionConElBeneficiario.Propio, DiasParaSubsanar,
            Horario, SinInhabiles, 2, Lima(3, 10));

        Assert.Equal("validacion", cambio.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.EnRevision, expediente.Estado);
    }

    [Fact]
    public void Un_motivo_de_mas_de_500_caracteres_es_validacion_y_no_observa()
    {
        // T393 (enmienda 15): el dominio aplica el maxLength 500 del contrato observarExpediente.
        var expediente = Presentar();

        var cambio = expediente.Observar(Mesa(), new string('m', Expediente.LongitudMaximaDelComentario + 1), [Clave(expediente, 0)],
            RelacionConElBeneficiario.Propio, DiasParaSubsanar, Horario, SinInhabiles, 2, Lima(3, 10));

        Assert.True(cambio.EsFallo);
        Assert.Equal("validacion", cambio.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.EnRevision, expediente.Estado);
        Assert.Equal(1, expediente.Version);
        Assert.False(expediente.PlazoSuspendido);
    }

    [Fact]
    public void Un_motivo_de_500_caracteres_exactos_observa()
    {
        var expediente = Presentar();
        var motivo = new string('m', Expediente.LongitudMaximaDelComentario);

        var cambio = expediente.Observar(Mesa(), $"  {motivo}  ", [Clave(expediente, 0)], RelacionConElBeneficiario.Propio,
            DiasParaSubsanar, Horario, SinInhabiles, 2, Lima(3, 10));

        Assert.True(cambio.EsExito);
        Assert.Equal(motivo, cambio.Valor.Observacion!.Motivo);
    }

    [Fact]
    public void Observar_exige_al_menos_un_requisito_y_que_todos_correspondan_al_expediente()
    {
        var expediente = Presentar();

        var sinRequisitos = expediente.Observar(Mesa(), "Motivo válido.", [], RelacionConElBeneficiario.Propio, DiasParaSubsanar,
            Horario, SinInhabiles, 2, Lima(3, 10));
        var cartaPoderSinSerApoderado = expediente.Observar(Mesa(), "Motivo válido.", [Clave(expediente, 1)],
            RelacionConElBeneficiario.Propio, DiasParaSubsanar, Horario, SinInhabiles, 2, Lima(3, 10));

        Assert.Equal("validacion", sinRequisitos.Error!.Codigo);
        Assert.Equal("validacion", cartaPoderSinSerApoderado.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.EnRevision, expediente.Estado);
    }

    [Fact]
    public void En_una_representacion_se_puede_observar_la_relacion_con_el_estudiante()
    {
        var expediente = Presentar();

        var cambio = expediente.Observar(Mesa(), "La relación no figura en los registros.", [ClaveDeVerificacion.RelacionEstudiante],
            RelacionConElBeneficiario.Madre, DiasParaSubsanar, Horario, SinInhabiles, 2, Lima(3, 10));

        Assert.True(cambio.EsExito);
        Assert.Equal([ClaveDeVerificacion.RelacionEstudiante], cambio.Valor.Observacion!.RequisitosObservados);
    }

    [Fact]
    public void Subsanar_en_plazo_reanuda_con_los_dias_restantes_y_conserva_la_presentacion()
    {
        var expediente = Presentar();
        var observacion = Observar(expediente, Lima(3, 10)).Observacion!;

        var cambio = expediente.Subsanar(expediente.SolicitanteId, observacion, Horario, SinInhabiles, 4, Lima(7, 9));

        Assert.True(cambio.EsExito);
        Assert.Equal(EstadoDeExpediente.EnRevision, expediente.Estado);
        Assert.False(expediente.PlazoSuspendido);
        Assert.Null(expediente.DiasRestantesSuspension);
        Assert.Equal(Lima(17, 17), expediente.VenceEn);
        Assert.Equal(new DateTimeOffset(2026, 9, 17, 5, 0, 0, TimeSpan.Zero), expediente.PorVencerDesde);
        Assert.Equal(Presentado, expediente.PresentadoEn);
        Assert.Equal(EstadoDeObservacion.Subsanada, observacion.Estado);
        Assert.Equal(Lima(7, 9), observacion.SubsanadaEn);
        Assert.Equal(
            [AccionDeMovimiento.Subsanado, AccionDeMovimiento.PlazoReanudado],
            cambio.Valor.Movimientos.Select(m => m.Accion));
        Assert.Equal(expediente.SolicitanteId, cambio.Valor.Movimientos[0].ActorId);
        Assert.Equal(Expediente.RolDelAdministrado, cambio.Valor.Movimientos[0].ActorRol);
    }

    [Fact]
    public void Subsanar_con_documentos_los_guarda_en_la_observacion_con_el_movimiento_subsanado()
    {
        // Enmienda 19 (T399, FR-292).
        var expediente = Presentar();
        var observacion = Observar(expediente, Lima(3, 10)).Observacion!;
        Guid[] documentos = [Guid.NewGuid(), Guid.NewGuid()];

        var cambio = expediente.Subsanar(expediente.SolicitanteId, observacion, Horario, SinInhabiles, 4, Lima(4, 9), documentos: documentos);

        Assert.Equal(documentos, observacion.AdjuntosDeSubsanacion);
        Assert.Equal(cambio.Valor.Movimientos.Single(m => m.Accion == AccionDeMovimiento.Subsanado).Id, observacion.MovimientoSubsanadoId);
    }

    [Fact]
    public void Una_observacion_pendiente_no_tiene_documentos_ni_movimiento_subsanado()
    {
        var observacion = Observar(Presentar(), Lima(3, 10)).Observacion!;

        Assert.Empty(observacion.AdjuntosDeSubsanacion);
        Assert.Null(observacion.MovimientoSubsanadoId);
    }

    [Theory]
    [InlineData(6, 10, 6, 15, 15)] // observado y subsanado el domingo: sin tiempo hábil, vence igual
    [InlineData(4, 18, 5, 10, 15)] // observado el viernes después del cierre y subsanado el sábado: vence igual
    [InlineData(3, 10, 3, 11, 15)] // observado y subsanado el mismo día hábil: vence igual
    [InlineData(3, 10, 4, 10, 16)] // subsanado un día hábil después: el período suspendido corre el vencimiento un día
    public void La_suspension_solo_corre_el_vencimiento_por_el_tiempo_habil_que_dura(
        int diaObservado, int horaObservado, int diaSubsanado, int horaSubsanado, int diaDelVencimiento)
    {
        // Enmienda 19 (T397, FR-243, FR-263): el original vence el martes 15/09 a las 17:00.
        var expediente = Presentar();
        var observacion = Observar(expediente, Lima(diaObservado, horaObservado)).Observacion!;

        var cambio = expediente.Subsanar(expediente.SolicitanteId, observacion, Horario, SinInhabiles, 4, Lima(diaSubsanado, horaSubsanado));

        Assert.True(cambio.EsExito);
        Assert.Equal(Lima(diaDelVencimiento, 17), expediente.VenceEn);
    }

    [Fact]
    public void El_comentario_de_la_subsanacion_queda_recortado_en_el_movimiento_subsanado_y_no_en_la_reanudacion()
    {
        // T391 (enmienda 13): un dato que el contrato acepta no se descarta.
        var expediente = Presentar();
        var observacion = Observar(expediente, Lima(3, 10)).Observacion!;

        var cambio = expediente.Subsanar(expediente.SolicitanteId, observacion, Horario, SinInhabiles, 4, Lima(7, 9), "  Adjunto la solicitud firmada.  ");

        Assert.True(cambio.EsExito);
        Assert.Equal("Adjunto la solicitud firmada.", cambio.Valor.Movimientos[0].Comentario);
        Assert.Null(cambio.Valor.Movimientos[1].Comentario);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Sin_comentario_el_movimiento_subsanado_no_lleva_comentario(string? comentario)
    {
        var expediente = Presentar();
        var observacion = Observar(expediente, Lima(3, 10)).Observacion!;

        var cambio = expediente.Subsanar(expediente.SolicitanteId, observacion, Horario, SinInhabiles, 4, Lima(7, 9), comentario);

        Assert.True(cambio.EsExito);
        Assert.Null(cambio.Valor.Movimientos[0].Comentario);
    }

    [Fact]
    public void Un_comentario_de_mas_de_500_caracteres_es_validacion_y_no_cambia_el_expediente()
    {
        var expediente = Presentar();
        var observacion = Observar(expediente, Lima(3, 10)).Observacion!;

        var cambio = expediente.Subsanar(
            expediente.SolicitanteId, observacion, Horario, SinInhabiles, 4, Lima(7, 9), new string('a', Expediente.LongitudMaximaDelComentario + 1));

        Assert.Equal("validacion", cambio.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.Observado, expediente.Estado);
        Assert.Equal(EstadoDeObservacion.Pendiente, observacion.Estado);
        Assert.True(expediente.PlazoSuspendido);
    }

    [Fact]
    public void Varias_observaciones_cada_una_con_su_plazo_y_su_suspension_sin_contar_los_periodos_suspendidos()
    {
        var expediente = Presentar();
        var primera = Observar(expediente, Lima(3, 10)).Observacion!;
        expediente.Subsanar(expediente.SolicitanteId, primera, Horario, SinInhabiles, 4, Lima(7, 9));

        // Martes 08/09 a las 10:00 quedan 7 días (9, 10, 11, 14, 15, 16 y 17); la subsanación vence el jueves 10/09.
        var segunda = Observar(expediente, Lima(8, 10), 6, "El sello no es legible.").Observacion!;
        Assert.Equal(7, expediente.DiasRestantesSuspension);
        Assert.Equal(Lima(10, 17), segunda.PlazoSubsanacionHasta);
        Assert.NotEqual(primera.Id, segunda.Id);

        // Subsanada el miércoles 09/09 a las 10:00: corren desde el 10 y vence el viernes 18/09.
        expediente.Subsanar(expediente.SolicitanteId, segunda, Horario, SinInhabiles, 8, Lima(9, 10));
        Assert.Equal(Lima(18, 17), expediente.VenceEn);
        Assert.Equal(EstadoDeExpediente.EnRevision, expediente.Estado);
    }

    [Fact]
    public void Con_el_plazo_de_subsanacion_vencido_no_se_puede_subsanar()
    {
        var expediente = Presentar();
        var observacion = Observar(expediente, Lima(3, 10)).Observacion!;

        var cambio = expediente.Subsanar(expediente.SolicitanteId, observacion, Horario, SinInhabiles, 4, Lima(8, 9));

        Assert.True(cambio.EsFallo);
        Assert.Equal("transicion_no_permitida", cambio.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.Observado, expediente.Estado);
        Assert.Equal(EstadoDeObservacion.Pendiente, observacion.Estado);
    }

    [Fact]
    public void La_observacion_figura_vencida_solo_despues_de_su_plazo()
    {
        var expediente = Presentar();
        var observacion = Observar(expediente, Lima(3, 10)).Observacion!;

        Assert.Equal(EstadoDeObservacion.Pendiente, observacion.EstadoEn(Lima(7, 17)));
        Assert.Equal(EstadoDeObservacion.Vencida, observacion.EstadoEn(Lima(7, 17).AddSeconds(1)));
    }

    [Fact]
    public void Solo_el_solicitante_subsana()
    {
        var expediente = Presentar();
        var observacion = Observar(expediente, Lima(3, 10)).Observacion!;

        var cambio = expediente.Subsanar(Guid.NewGuid(), observacion, Horario, SinInhabiles, 4, Lima(7, 9));

        Assert.True(cambio.EsFallo);
        Assert.Equal("sin_permiso", cambio.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.Observado, expediente.Estado);
    }

    [Fact]
    public void Con_la_subsanacion_vencida_mesa_de_partes_archiva_como_no_presentado()
    {
        var expediente = Presentar();
        var observacion = Observar(expediente, Lima(3, 10)).Observacion!;

        var cambio = expediente.ArchivarComoNoPresentado(Mesa(), "No subsanó en el plazo.", observacion, 4, Lima(8, 9));

        Assert.True(cambio.EsExito);
        Assert.Equal(EstadoDeExpediente.Archivado, expediente.Estado);
        var archivado = Assert.Single(cambio.Valor.Movimientos);
        Assert.Equal(AccionDeMovimiento.Archivado, archivado.Accion);
        Assert.Equal("No subsanó en el plazo.", archivado.Comentario);
    }

    [Fact]
    public void Un_motivo_de_archivo_de_mas_de_500_caracteres_es_validacion_y_no_archiva()
    {
        // T394 (enmienda 16): el dominio aplica el maxLength 500 del motivo de ConMotivo.
        var expediente = Presentar();
        var observacion = Observar(expediente, Lima(3, 10)).Observacion!;
        var version = expediente.Version;

        var cambio = expediente.ArchivarComoNoPresentado(Mesa(), new string('a', Expediente.LongitudMaximaDelComentario + 1), observacion, 4, Lima(8, 9));

        Assert.True(cambio.EsFallo);
        Assert.Equal("validacion", cambio.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.Observado, expediente.Estado);
        Assert.Equal(version, expediente.Version);
    }

    [Fact]
    public void Un_motivo_de_archivo_de_500_caracteres_exactos_archiva()
    {
        var expediente = Presentar();
        var observacion = Observar(expediente, Lima(3, 10)).Observacion!;
        var motivo = new string('a', Expediente.LongitudMaximaDelComentario);

        var cambio = expediente.ArchivarComoNoPresentado(Mesa(), $" {motivo} ", observacion, 4, Lima(8, 9));

        Assert.True(cambio.EsExito);
        Assert.Equal(EstadoDeExpediente.Archivado, expediente.Estado);
        Assert.Equal(motivo, cambio.Valor.Movimientos[0].Comentario);
    }

    [Fact]
    public void Con_la_subsanacion_aun_en_plazo_no_se_archiva()
    {
        var expediente = Presentar();
        var observacion = Observar(expediente, Lima(3, 10)).Observacion!;

        var cambio = expediente.ArchivarComoNoPresentado(Mesa(), "No subsanó en el plazo.", observacion, 4, Lima(7, 16));

        Assert.True(cambio.EsFallo);
        Assert.Equal("transicion_no_permitida", cambio.Error!.Codigo);
        Assert.Equal(EstadoDeExpediente.Observado, expediente.Estado);
    }

    [Fact]
    public void Un_expediente_observado_no_se_vuelve_a_observar_hasta_subsanar()
    {
        var expediente = Presentar();
        Observar(expediente, Lima(3, 10));

        var otra = expediente.Observar(Mesa(), "Otro motivo.", [Clave(expediente, 0)], RelacionConElBeneficiario.Propio,
            DiasParaSubsanar, Horario, SinInhabiles, 4, Lima(3, 11));

        Assert.Equal("transicion_no_permitida", otra.Error!.Codigo);
    }
}
