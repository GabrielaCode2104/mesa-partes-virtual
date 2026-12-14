using MesaPartes.Application.Compartido;

namespace MesaPartes.Application.Tests.Compartido;

/// <summary>
/// Enmienda 31 (T480, RNF-29 b): toda fecha y hora que ve una persona en un correo o un aviso se escribe <c>dd/mm/aaaa</c> y la hora
/// con «a. m.» o «p. m.», en la hora de Lima. Es la única función de formato del servidor.
/// </summary>
public sealed class FormatoDeFechasTests
{
    private static DateTimeOffset EnLima(int anio, int mes, int dia, int hora, int minuto)
        => new(anio, mes, dia, hora, minuto, 0, TimeSpan.FromHours(-5));

    [Theory]
    [InlineData(2026, 9, 7, 8, 0, "07/09/2026 8:00 a. m.")]
    [InlineData(2026, 12, 4, 11, 40, "04/12/2026 11:40 a. m.")]
    [InlineData(2026, 9, 2, 10, 0, "02/09/2026 10:00 a. m.")]
    [InlineData(2026, 12, 3, 15, 27, "03/12/2026 3:27 p. m.")]
    [InlineData(2026, 12, 3, 12, 0, "03/12/2026 12:00 p. m.")]
    [InlineData(2026, 12, 3, 0, 5, "03/12/2026 12:05 a. m.")]
    [InlineData(2026, 12, 3, 23, 59, "03/12/2026 11:59 p. m.")]
    public void La_fecha_y_la_hora_van_como_dd_mm_aaaa_con_a_m_o_p_m(int anio, int mes, int dia, int hora, int minuto, string esperado)
    {
        Assert.Equal(esperado, FormatoDeFechas.FechaYHora(EnLima(anio, mes, dia, hora, minuto)));
    }

    [Fact]
    public void Un_instante_en_UTC_se_escribe_en_la_hora_de_Lima()
    {
        // 2026-09-07 13:00 UTC son las 8:00 a. m. en Lima (UTC-5).
        Assert.Equal("07/09/2026 8:00 a. m.", FormatoDeFechas.FechaYHora(new DateTimeOffset(2026, 9, 7, 13, 0, 0, TimeSpan.Zero)));
        // Pasada la medianoche en UTC todavía es el día anterior en Lima.
        Assert.Equal("06/09/2026 7:30 p. m.", FormatoDeFechas.FechaYHora(new DateTimeOffset(2026, 9, 7, 0, 30, 0, TimeSpan.Zero)));
    }

    [Theory]
    [InlineData(7, 30, "7:30 a. m.")]
    [InlineData(13, 30, "1:30 p. m.")]
    [InlineData(17, 0, "5:00 p. m.")]
    public void La_hora_sola_lleva_a_m_o_p_m(int hora, int minuto, string esperado)
    {
        Assert.Equal(esperado, FormatoDeFechas.Hora(new TimeOnly(hora, minuto)));
    }

    [Fact]
    public void La_fecha_sola_va_como_dd_mm_aaaa()
    {
        Assert.Equal("07/09/2026", FormatoDeFechas.Fecha(new DateOnly(2026, 9, 7)));
    }
}
