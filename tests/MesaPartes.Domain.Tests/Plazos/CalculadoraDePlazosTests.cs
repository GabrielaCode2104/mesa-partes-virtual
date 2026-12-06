using System.Globalization;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Plazos;

namespace MesaPartes.Domain.Tests.Plazos;

/// <summary>
/// T207 (FR-241 a FR-243, FR-256, SC-206, R-208): cómputo de plazos en días hábiles sobre calendarios armados en memoria y con
/// un reloj fijo. Todas las horas del texto son de America/Lima (UTC-5). Septiembre de 2026: el 1 es martes, el 8 es inhábil de
/// la institución y no hay feriados nacionales (T360 pasó estas pruebas de diciembre a septiembre: el 8 y el 9 de diciembre son
/// feriados desde la enmienda 9; los feriados se prueban en <see cref="FeriadosNacionalesTests"/>).
/// </summary>
public class CalculadoraDePlazosTests
{
    private static readonly IReadOnlySet<DateOnly> SinInhabiles = new HashSet<DateOnly>();
    private static readonly IReadOnlySet<DateOnly> ConOchoDeSeptiembre = new HashSet<DateOnly> { new(2026, 9,8) };

    private static DateTimeOffset Lima(string fechaYHora)
        => DateTimeOffset.Parse(fechaYHora + "-05:00", CultureInfo.InvariantCulture).ToUniversalTime();

    /// <summary>Lunes a viernes de 08:00 a 13:00 y de 14:00 a 17:00 (con refrigerio).</summary>
    private static HorarioDeAtencion HorarioConRefrigerio()
        => HorarioDeAtencion.Crear(Enumerable.Range(1, 5).SelectMany(dia => new[]
        {
            new TramoDeAtencion(dia, new TimeOnly(8, 0), new TimeOnly(13, 0)),
            new TramoDeAtencion(dia, new TimeOnly(14, 0), new TimeOnly(17, 0)),
        })).Valor;

    /// <summary>Como el anterior, pero el miércoles solo se atiende de 08:00 a 13:00.</summary>
    private static HorarioDeAtencion HorarioConMiercolesCorto()
        => HorarioDeAtencion.Crear(Enumerable.Range(1, 5).SelectMany(dia => dia == 3
            ? new[] { new TramoDeAtencion(dia, new TimeOnly(8, 0), new TimeOnly(13, 0)) }
            : [new TramoDeAtencion(dia, new TimeOnly(8, 0), new TimeOnly(13, 0)), new TramoDeAtencion(dia, new TimeOnly(14, 0), new TimeOnly(17, 0))])).Valor;

    private static PlazoCalculado Calcular(string inicio, int dias, IReadOnlySet<DateOnly>? inhabiles = null, HorarioDeAtencion? horario = null)
    {
        var resultado = CalculadoraDePlazos.Calcular(Lima(inicio), dias, horario ?? HorarioConRefrigerio(), inhabiles ?? SinInhabiles);
        Assert.True(resultado.EsExito, resultado.Error?.Mensaje);
        return resultado.Valor;
    }

    // ---------- inicio y vencimiento ----------

    [Fact]
    public void El_ejemplo_del_plazo_de_cinco_dias_con_el_8_inhabil_vence_el_9_a_las_17_horas()
    {
        var plazo = Calcular("2026-09-01T10:20", 5, ConOchoDeSeptiembre);

        Assert.Equal(Lima("2026-09-09T17:00"), plazo.VenceEn); // cuentan el 2, 3, 4, 7 y 9
    }

    [Fact]
    public void Sin_dia_inhabil_los_mismos_cinco_dias_vencen_el_8()
    {
        Assert.Equal(Lima("2026-09-08T17:00"), Calcular("2026-09-01T10:20", 5).VenceEn);
    }

    [Fact]
    public void El_dia_cero_no_se_cuenta_aunque_el_inicio_sea_al_abrir()
    {
        var plazo = Calcular("2026-09-01T08:00", 1);

        Assert.Equal(Lima("2026-09-02T17:00"), plazo.VenceEn);
        Assert.Equal(Lima("2026-09-01T08:00"), plazo.InicioEfectivo);
    }

    [Fact]
    public void Un_inicio_dentro_del_horario_empieza_en_ese_mismo_instante()
    {
        Assert.Equal(Lima("2026-09-01T10:20"), Calcular("2026-09-01T10:20", 3).InicioEfectivo);
    }

    [Fact]
    public void Un_viernes_a_las_18_el_computo_empieza_el_lunes_al_abrir()
    {
        var plazo = Calcular("2026-09-04T18:00", 1);

        Assert.Equal(Lima("2026-09-07T08:00"), plazo.InicioEfectivo);
        Assert.Equal(Lima("2026-09-08T17:00"), plazo.VenceEn); // el lunes es el día cero y no se cuenta
    }

    [Fact]
    public void Un_inicio_en_fin_de_semana_empieza_el_lunes_al_abrir()
    {
        var plazo = Calcular("2026-09-05T10:00", 1);

        Assert.Equal(Lima("2026-09-07T08:00"), plazo.InicioEfectivo);
        Assert.Equal(Lima("2026-09-08T17:00"), plazo.VenceEn);
    }

    [Fact]
    public void Un_inicio_en_el_refrigerio_empieza_al_reabrir_el_mismo_dia()
    {
        var plazo = Calcular("2026-09-01T13:30", 1);

        Assert.Equal(Lima("2026-09-01T14:00"), plazo.InicioEfectivo);
        Assert.Equal(Lima("2026-09-02T17:00"), plazo.VenceEn);
    }

    [Fact]
    public void Un_inicio_antes_de_abrir_empieza_al_abrir_el_mismo_dia()
    {
        Assert.Equal(Lima("2026-09-01T08:00"), Calcular("2026-09-01T06:15", 1).InicioEfectivo);
    }

    [Fact]
    public void Un_inicio_despues_del_cierre_empieza_al_abrir_el_siguiente_dia_habil()
    {
        Assert.Equal(Lima("2026-09-02T08:00"), Calcular("2026-09-01T17:00", 1).InicioEfectivo);
    }

    [Fact]
    public void Un_inicio_en_un_dia_inhabil_empieza_al_abrir_el_siguiente_dia_habil()
    {
        var plazo = Calcular("2026-09-08T10:00", 1, ConOchoDeSeptiembre);

        Assert.Equal(Lima("2026-09-09T08:00"), plazo.InicioEfectivo);
        Assert.Equal(Lima("2026-09-10T17:00"), plazo.VenceEn);
    }

    [Fact]
    public void El_vencimiento_es_el_cierre_del_ultimo_tramo_de_ese_dia_aunque_cierre_antes()
    {
        var plazo = Calcular("2026-09-07T09:00", 2, horario: HorarioConMiercolesCorto());

        Assert.Equal(Lima("2026-09-09T13:00"), plazo.VenceEn); // el miércoles se atiende hasta las 13:00
    }

    [Fact]
    public void Un_plazo_de_cero_dias_vence_al_cierre_del_dia_de_inicio()
    {
        Assert.Equal(Lima("2026-09-01T17:00"), Calcular("2026-09-01T10:20", 0).VenceEn);
    }

    [Fact]
    public void Un_plazo_largo_cruza_semanas_y_dias_inhabiles()
    {
        var inhabiles = new HashSet<DateOnly> { new(2026, 9,8), new(2026, 9,25) };

        // Desde el martes 1: 15 días hábiles = 2,3,4,7,9,10,11,14,15,16,17,18,21,22,23 → miércoles 23.
        Assert.Equal(Lima("2026-09-23T17:00"), Calcular("2026-09-01T10:20", 15, inhabiles).VenceEn);
    }

    // ---------- por vencer y vencido (FR-256) ----------

    [Fact]
    public void Por_vencer_desde_es_el_inicio_del_dia_del_vencimiento_en_Lima()
    {
        var plazo = Calcular("2026-09-01T10:20", 5, ConOchoDeSeptiembre);

        Assert.Equal(Lima("2026-09-09T00:00"), plazo.PorVencerDesde);
    }

    [Fact]
    public void El_estado_del_plazo_se_calcula_con_un_reloj_fijo()
    {
        var plazo = Calcular("2026-09-01T10:20", 5, ConOchoDeSeptiembre);

        Assert.Equal(EstadoDelPlazo.EnPlazo, plazo.EstadoEn(new RelojFijo(Lima("2026-09-07T12:00")).AhoraUtc));
        Assert.Equal(EstadoDelPlazo.EnPlazo, plazo.EstadoEn(new RelojFijo(Lima("2026-09-08T23:59")).AhoraUtc));
        Assert.Equal(EstadoDelPlazo.PorVencer, plazo.EstadoEn(new RelojFijo(Lima("2026-09-09T00:00")).AhoraUtc));
        Assert.Equal(EstadoDelPlazo.PorVencer, plazo.EstadoEn(new RelojFijo(Lima("2026-09-09T17:00")).AhoraUtc)); // al cierre aún no vence
        Assert.Equal(EstadoDelPlazo.Vencido, plazo.EstadoEn(new RelojFijo(Lima("2026-09-09T17:00:01")).AhoraUtc));
    }

    // ---------- entradas inválidas ----------

    [Fact]
    public void Un_horario_sin_tramos_no_permite_calcular_plazos()
    {
        var sinTramos = HorarioDeAtencion.Crear([]).Valor;

        var resultado = CalculadoraDePlazos.Calcular(Lima("2026-09-01T10:20"), 3, sinTramos, SinInhabiles);

        Assert.True(resultado.EsFallo);
        Assert.Equal("sin_horario_de_atencion", resultado.Error!.Codigo);
    }

    [Fact]
    public void Un_plazo_negativo_se_rechaza()
    {
        var resultado = CalculadoraDePlazos.Calcular(Lima("2026-09-01T10:20"), -1, HorarioConRefrigerio(), SinInhabiles);

        Assert.True(resultado.EsFallo);
        Assert.Equal("plazo_invalido", resultado.Error!.Codigo);
    }

    [Fact]
    public void Si_todos_los_dias_son_inhabiles_el_calculo_termina_con_un_error_y_no_se_cuelga()
    {
        // 3700 días inhábiles seguidos: más que el tope de búsqueda de la calculadora (3650 días).
        var todos = Enumerable.Range(0, 3700).Select(i => new DateOnly(2026, 9, 1).AddDays(i)).ToHashSet();

        var resultado = CalculadoraDePlazos.Calcular(Lima("2026-09-01T10:20"), 2, HorarioConRefrigerio(), todos);

        Assert.True(resultado.EsFallo);
        Assert.Equal("sin_dias_habiles", resultado.Error!.Codigo);
    }

    // ---------- plazos concretos del módulo ----------

    [Fact]
    public void El_plazo_de_subsanacion_de_dos_dias_habiles_se_calcula_con_la_misma_regla()
    {
        // Observación el jueves 3 a las 15:00: cuentan el viernes 4 y el lunes 7.
        Assert.Equal(Lima("2026-09-07T17:00"), Calcular("2026-09-03T15:00", 2).VenceEn);
    }

    [Fact]
    public void Los_cinco_dias_habiles_de_la_notificacion_se_calculan_con_la_misma_regla()
    {
        Assert.Equal(Lima("2026-09-21T17:00"), Calcular("2026-09-14T09:00", 5).VenceEn); // 15, 16, 17, 18 y 21
    }

    // ---------- suspensión por observación (FR-243) ----------

    [Fact]
    public void Al_observar_se_guardan_los_dias_habiles_completos_que_quedan_hasta_el_vencimiento()
    {
        var venceEn = Lima("2026-09-09T17:00");

        var suspension = Suspension.Crear(Lima("2026-09-03T11:00"), venceEn, HorarioConRefrigerio(), ConOchoDeSeptiembre);

        Assert.Equal(3, suspension.DiasRestantes); // el 4, el 7 y el 9 (el 8 es inhábil)
        Assert.Equal(Lima("2026-09-03T11:00"), suspension.SuspendidaEn);
    }

    [Theory]
    [InlineData("2026-09-03T08:00")]
    [InlineData("2026-09-03T16:59")]
    public void La_hora_de_la_observacion_dentro_del_horario_no_cambia_los_dias_restantes(string observacion)
    {
        var suspension = Suspension.Crear(Lima(observacion), Lima("2026-09-09T17:00"), HorarioConRefrigerio(), ConOchoDeSeptiembre);

        Assert.Equal(3, suspension.DiasRestantes);
    }

    [Theory]
    [InlineData("2026-09-03T22:00", 2)] // después del cierre: el día cero es el viernes 4, cuentan el 7 y el 9
    [InlineData("2026-09-05T10:00", 1)] // sábado: el día cero es el lunes 7, cuenta el 9 (el 8 es inhábil)
    public void Observar_fuera_del_horario_cuenta_desde_el_dia_del_siguiente_momento_habil(string observacion, int restantes)
    {
        // Enmienda 19 (T397): el día cero de la suspensión es el mismo que tendría la reanudación en ese instante.
        var suspension = Suspension.Crear(Lima(observacion), Lima("2026-09-09T17:00"), HorarioConRefrigerio(), ConOchoDeSeptiembre);

        Assert.Equal(restantes, suspension.DiasRestantes);
        Assert.Equal(restantes, CalculadoraDePlazos.DiasHabilesRestantes(
            Lima(observacion), Lima("2026-09-09T17:00"), HorarioConRefrigerio(), ConOchoDeSeptiembre));
    }

    [Fact]
    public void El_traslado_que_vence_el_28_12_observado_y_subsanado_el_domingo_06_12_sigue_venciendo_el_28_12()
    {
        // Enmienda 19 (T397): el caso del recorrido T294, expediente 2026-000003. El domingo no hay tiempo hábil.
        var horario = HorarioConRefrigerio();
        var venceEn = Lima("2026-12-28T17:00");
        var restantes = CalculadoraDePlazos.DiasHabilesRestantes(Lima("2026-12-06T10:00"), venceEn, horario, SinInhabiles);

        var reanudado = CalculadoraDePlazos.Calcular(Lima("2026-12-06T15:00"), restantes, horario, SinInhabiles);

        Assert.Equal(venceEn, reanudado.Valor.VenceEn);
    }

    [Fact]
    public void Observar_el_dia_del_vencimiento_o_despues_deja_cero_dias()
    {
        var venceEn = Lima("2026-09-09T17:00");

        Assert.Equal(0, Suspension.Crear(Lima("2026-09-09T10:00"), venceEn, HorarioConRefrigerio(), ConOchoDeSeptiembre).DiasRestantes);
        Assert.Equal(0, Suspension.Crear(Lima("2026-09-10T10:00"), venceEn, HorarioConRefrigerio(), ConOchoDeSeptiembre).DiasRestantes);
    }

    [Fact]
    public void Al_subsanar_el_vencimiento_se_recalcula_desde_la_subsanacion_con_los_dias_restantes()
    {
        var suspension = Suspension.Crear(Lima("2026-09-03T11:00"), Lima("2026-09-09T17:00"), HorarioConRefrigerio(), ConOchoDeSeptiembre);

        var reanudado = suspension.Reanudar(Lima("2026-09-14T09:00"), HorarioConRefrigerio(), ConOchoDeSeptiembre);

        Assert.True(reanudado.EsExito);
        Assert.Equal(Lima("2026-09-17T17:00"), reanudado.Valor.VenceEn); // 15, 16 y 17
        Assert.Equal(Lima("2026-09-17T00:00"), reanudado.Valor.PorVencerDesde);
    }

    [Fact]
    public void El_periodo_suspendido_no_cuenta_dentro_del_plazo_total()
    {
        var horario = HorarioConRefrigerio();
        var original = Calcular("2026-09-01T10:20", 5, ConOchoDeSeptiembre);
        var suspension = Suspension.Crear(Lima("2026-09-03T11:00"), original.VenceEn, horario, ConOchoDeSeptiembre);

        // Se subsana tres semanas después: el vencimiento sigue a 3 días hábiles de la subsanación, no del original.
        var reanudado = suspension.Reanudar(Lima("2026-09-28T10:00"), horario, ConOchoDeSeptiembre).Valor;

        Assert.Equal(Lima("2026-10-01T17:00"), reanudado.VenceEn);
    }

    [Fact]
    public void Una_reanudacion_con_cero_dias_vence_al_cierre_del_dia_de_la_subsanacion()
    {
        var suspension = Suspension.Crear(Lima("2026-09-09T10:00"), Lima("2026-09-09T17:00"), HorarioConRefrigerio(), ConOchoDeSeptiembre);

        var reanudado = suspension.Reanudar(Lima("2026-09-14T09:00"), HorarioConRefrigerio(), ConOchoDeSeptiembre).Valor;

        Assert.Equal(Lima("2026-09-14T17:00"), reanudado.VenceEn);
    }

    private sealed class RelojFijo(DateTimeOffset ahora) : IReloj
    {
        public DateTimeOffset AhoraUtc { get; } = ahora;
    }
}
