using System.Globalization;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Plazos;

namespace MesaPartes.Domain.Tests.Plazos;

/// <summary>
/// T360 (enmienda 9, FR-241, FR-275, R-223): días hábiles de lunes a viernes sin feriados nacionales, aunque la institución no
/// los haya registrado y aunque su horario tenga tramos en fin de semana. Horas de America/Lima (UTC-5).
/// </summary>
public class FeriadosNacionalesTests
{
    private static readonly IReadOnlySet<DateOnly> SinInhabiles = new HashSet<DateOnly>();

    private static DateTimeOffset Lima(string fechaYHora)
        => DateTimeOffset.Parse(fechaYHora + "-05:00", CultureInfo.InvariantCulture).ToUniversalTime();

    private static HorarioDeAtencion Horario(int primerDia, int ultimoDia)
        => HorarioDeAtencion.Crear(Enumerable.Range(primerDia, ultimoDia - primerDia + 1).SelectMany(dia => new[]
        {
            new TramoDeAtencion(dia, new TimeOnly(8, 0), new TimeOnly(13, 0)),
            new TramoDeAtencion(dia, new TimeOnly(14, 0), new TimeOnly(17, 0)),
        })).Valor;

    private static PlazoCalculado Calcular(string inicio, int dias, HorarioDeAtencion horario)
    {
        var resultado = CalculadoraDePlazos.Calcular(Lima(inicio), dias, horario, SinInhabiles);
        Assert.True(resultado.EsExito, resultado.Error?.Mensaje);
        return resultado.Valor;
    }

    [Fact]
    public void El_caso_del_recorrido_pagado_el_jueves_3_de_diciembre_con_5_dias_vence_el_lunes_14()
    {
        // Cuentan el 4, 7, 10, 11 y 14; el 8 (Inmaculada Concepción) y el 9 (Batalla de Ayacucho) son feriados nacionales.
        var plazo = Calcular("2026-12-03T10:00", 5, Horario(1, 5));

        Assert.Equal(Lima("2026-12-14T17:00"), plazo.VenceEn);
        Assert.Equal(DayOfWeek.Monday, CalendarioDeLima.HoraDeLima(plazo.VenceEn).DayOfWeek);
    }

    [Fact]
    public void Con_tramos_el_sabado_y_el_domingo_el_mismo_caso_tambien_vence_el_lunes_14()
    {
        Assert.Equal(Lima("2026-12-14T17:00"), Calcular("2026-12-03T10:00", 5, Horario(1, 7)).VenceEn);
    }

    [Theory]
    [InlineData("2026-12-03T10:00", 1)]
    [InlineData("2026-12-03T10:00", 2)]
    [InlineData("2026-12-04T16:00", 3)]
    [InlineData("2026-12-23T09:00", 4)]
    [InlineData("2027-03-22T09:00", 7)]
    [InlineData("2027-07-26T09:00", 3)]
    public void Ningun_plazo_vence_en_sabado_domingo_ni_feriado_aunque_el_horario_atienda_toda_la_semana(string inicio, int dias)
    {
        var vence = DateOnly.FromDateTime(CalendarioDeLima.HoraDeLima(Calcular(inicio, dias, Horario(1, 7)).VenceEn));

        Assert.NotEqual(DayOfWeek.Saturday, vence.DayOfWeek);
        Assert.NotEqual(DayOfWeek.Sunday, vence.DayOfWeek);
        Assert.False(FeriadosNacionales.EsFeriado(vence), $"Vence el {vence:dd/MM/yyyy}, que es feriado.");
    }

    [Fact]
    public void Un_presentado_en_feriado_empieza_a_contar_el_siguiente_dia_habil()
    {
        // Martes 8 de diciembre (feriado) → inicio el jueves 10 a las 08:00; el día cero es el 10 y el primero contado, el 11.
        var plazo = Calcular("2026-12-08T10:00", 1, Horario(1, 5));

        Assert.Equal(Lima("2026-12-10T08:00"), plazo.InicioEfectivo);
        Assert.Equal(Lima("2026-12-11T17:00"), plazo.VenceEn);
    }

    public static TheoryData<int, string[]> FeriadosPorAnio => new()
    {
        {
            2026,
            ["2026-01-01", "2026-04-02", "2026-04-03", "2026-05-01", "2026-06-07", "2026-06-29", "2026-07-23", "2026-07-28",
             "2026-07-29", "2026-08-06", "2026-08-30", "2026-10-08", "2026-11-01", "2026-12-08", "2026-12-09", "2026-12-25"]
        },
        {
            2027,
            ["2027-01-01", "2027-03-25", "2027-03-26", "2027-05-01", "2027-06-07", "2027-06-29", "2027-07-23", "2027-07-28",
             "2027-07-29", "2027-08-06", "2027-08-30", "2027-10-08", "2027-11-01", "2027-12-08", "2027-12-09", "2027-12-25"]
        },
    };

    [Theory]
    [MemberData(nameof(FeriadosPorAnio))]
    public void El_catalogo_tiene_los_16_feriados_nacionales_del_anio(int anio, string[] esperados)
    {
        var feriados = FeriadosNacionales.DelAnio(anio).Select(f => f.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToArray();

        Assert.Equal(esperados, feriados);
    }

    [Theory]
    [InlineData("2026-04-01", false)]
    [InlineData("2026-04-02", true)]
    [InlineData("2026-12-07", false)]
    [InlineData("2026-12-09", true)]
    [InlineData("2027-03-26", true)]
    [InlineData("2027-04-02", false)]
    [InlineData("2028-04-13", true)]
    public void Reconoce_cada_fecha(string fecha, bool esFeriado)
    {
        Assert.Equal(esFeriado, FeriadosNacionales.EsFeriado(DateOnly.ParseExact(fecha, "yyyy-MM-dd", CultureInfo.InvariantCulture)));
    }
}
