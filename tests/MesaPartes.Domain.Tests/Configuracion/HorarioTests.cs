using System.Globalization;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;

namespace MesaPartes.Domain.Tests.Configuracion;

/// <summary>T118 (FR-030): el horario de atención por día de la semana no admite tramos superpuestos ni cierres anteriores a la apertura.</summary>
public sealed class HorarioTests
{
    private static TramoDeAtencion Tramo(int dia, string apertura, string cierre)
        => new(dia, Hora(apertura), Hora(cierre));

    private static TimeOnly Hora(string hora) => TimeOnly.Parse(hora, CultureInfo.InvariantCulture);

    [Fact]
    public void Un_horario_sin_tramos_es_valido_y_significa_que_no_hay_atencion()
    {
        var resultado = HorarioDeAtencion.Crear([]);

        Assert.True(resultado.EsExito);
        Assert.Empty(resultado.Valor!.Tramos);
    }

    [Fact]
    public void Varios_tramos_del_mismo_dia_sin_superponerse_son_validos_y_quedan_ordenados()
    {
        var resultado = HorarioDeAtencion.Crear([Tramo(1, "14:00", "17:00"), Tramo(1, "08:00", "13:00"), Tramo(2, "08:00", "13:00")]);

        Assert.True(resultado.EsExito);
        Assert.Equal(
            [(1, "08:00"), (1, "14:00"), (2, "08:00")],
            resultado.Valor!.Tramos.Select(t => (t.DiaSemana, t.Apertura.ToString("HH:mm", CultureInfo.InvariantCulture))));
    }

    [Fact]
    public void Dos_tramos_que_se_tocan_en_el_borde_no_se_superponen()
    {
        Assert.True(HorarioDeAtencion.Crear([Tramo(3, "08:00", "12:00"), Tramo(3, "12:00", "15:00")]).EsExito);
    }

    [Theory]
    [InlineData("08:00", "08:00")]
    [InlineData("13:00", "08:00")]
    public void El_cierre_debe_ser_posterior_a_la_apertura(string apertura, string cierre)
    {
        var resultado = HorarioDeAtencion.Crear([Tramo(1, apertura, cierre)]);

        Assert.True(resultado.EsFallo);
        Assert.Equal("horario_invalido", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.Validacion, resultado.Error.Tipo);
        Assert.Contains("cierre", resultado.Error.Mensaje, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("08:00", "13:00", "12:59", "15:00")]
    [InlineData("08:00", "13:00", "09:00", "10:00")]
    [InlineData("08:00", "13:00", "08:00", "13:00")]
    [InlineData("09:00", "10:00", "08:00", "13:00")]
    public void Los_tramos_superpuestos_del_mismo_dia_se_rechazan(string apertura1, string cierre1, string apertura2, string cierre2)
    {
        var resultado = HorarioDeAtencion.Crear([Tramo(5, apertura1, cierre1), Tramo(5, apertura2, cierre2)]);

        Assert.True(resultado.EsFallo);
        Assert.Equal("horario_invalido", resultado.Error!.Codigo);
        Assert.Contains("superpone", resultado.Error.Mensaje, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Los_mismos_horarios_en_dias_distintos_no_se_superponen()
    {
        Assert.True(HorarioDeAtencion.Crear([Tramo(1, "08:00", "13:00"), Tramo(2, "08:00", "13:00")]).EsExito);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    [InlineData(-1)]
    public void El_dia_de_la_semana_va_de_1_lunes_a_7_domingo(int dia)
    {
        var resultado = HorarioDeAtencion.Crear([Tramo(dia, "08:00", "13:00")]);

        Assert.True(resultado.EsFallo);
        Assert.Equal("horario_invalido", resultado.Error!.Codigo);
    }

    [Theory]
    [InlineData("08:00", true)]
    [InlineData("07:59", false)]
    [InlineData("12:59", true)]
    [InlineData("13:00", false)]
    public void Un_instante_esta_en_horario_si_cae_dentro_de_un_tramo_del_dia(string hora, bool esperado)
    {
        var horario = HorarioDeAtencion.Crear([Tramo(1, "08:00", "13:00")]).Valor!;

        Assert.Equal(esperado, horario.EstaEnHorario(1, Hora(hora)));
        Assert.False(horario.EstaEnHorario(2, Hora(hora)));
    }

    /// <summary>T172 (FR-030, escenario 17): con el refrigerio de 13:00 a 14:00 hay dos tramos el mismo día; el cierre de cada tramo queda fuera.</summary>
    [Theory]
    [InlineData("07:59", false)]
    [InlineData("08:00", true)]
    [InlineData("12:59", true)]
    [InlineData("13:00", false)] // cierre del tramo de la mañana
    [InlineData("13:30", false)] // refrigerio
    [InlineData("13:59", false)]
    [InlineData("14:00", true)] // apertura del tramo de la tarde
    [InlineData("16:59", true)]
    [InlineData("17:00", false)] // cierre del tramo de la tarde
    [InlineData("23:59", false)]
    public void Con_dos_tramos_el_mismo_dia_el_refrigerio_y_los_cierres_quedan_fuera_del_horario(string hora, bool esperado)
    {
        var horario = HorarioDeAtencion.Crear([Tramo(1, "14:00", "17:00"), Tramo(1, "08:00", "13:00")]).Valor!;

        Assert.Equal(esperado, horario.EstaEnHorario(1, Hora(hora)));
        Assert.False(horario.EstaEnHorario(2, Hora(hora)));
    }

    [Fact]
    public void Un_tramo_de_la_tarde_que_empieza_justo_al_cierre_de_la_manana_no_deja_hueco()
    {
        var horario = HorarioDeAtencion.Crear([Tramo(3, "08:00", "13:00"), Tramo(3, "13:00", "17:00")]).Valor!;

        Assert.True(horario.EstaEnHorario(3, Hora("12:59")));
        Assert.True(horario.EstaEnHorario(3, Hora("13:00")));
        Assert.False(horario.EstaEnHorario(3, Hora("17:00")));
    }

    [Fact]
    public void Tres_tramos_del_mismo_dia_se_validan_entre_si_y_quedan_ordenados()
    {
        var valido = HorarioDeAtencion.Crear([Tramo(4, "15:00", "17:00"), Tramo(4, "08:00", "10:00"), Tramo(4, "11:00", "13:00")]);
        var cruzado = HorarioDeAtencion.Crear([Tramo(4, "08:00", "10:00"), Tramo(4, "11:00", "13:00"), Tramo(4, "12:00", "17:00")]);

        Assert.True(valido.EsExito);
        Assert.Equal(["08:00", "11:00", "15:00"], valido.Valor!.Tramos.Select(t => t.Apertura.ToString("HH:mm", CultureInfo.InvariantCulture)));
        Assert.True(cruzado.EsFallo);
        Assert.Equal("horario_invalido", cruzado.Error!.Codigo);
    }

    [Theory]
    [InlineData(2026, 12, 7, 1)] // lunes
    [InlineData(2026, 12, 12, 6)] // sábado
    [InlineData(2026, 12, 13, 7)] // domingo
    public void El_dia_de_la_semana_se_numera_de_1_lunes_a_7_domingo(int anio, int mes, int dia, int esperado)
    {
        Assert.Equal(esperado, HorarioDeAtencion.NumeroDeDia(new DateOnly(anio, mes, dia)));
    }
}
