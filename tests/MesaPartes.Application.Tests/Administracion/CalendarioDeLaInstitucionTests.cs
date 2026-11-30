using System.Globalization;
using MesaPartes.Application.Administracion;
using MesaPartes.Domain.Configuracion;

namespace MesaPartes.Application.Tests.Administracion;

/// <summary>T124 (FR-032): el calendario que los demás módulos usan para plazos y horarios de notificación.</summary>
public sealed class CalendarioDeLaInstitucionTests
{
    private static TramoDeAtencion Tramo(int dia, string apertura, string cierre)
        => new(dia, TimeOnly.Parse(apertura, CultureInfo.InvariantCulture), TimeOnly.Parse(cierre, CultureInfo.InvariantCulture));

    private static DateTimeOffset UtcDeLima(string fechaHoraLima)
        => DateTimeOffset.Parse(fechaHoraLima + "-05:00", CultureInfo.InvariantCulture).ToUniversalTime();

    private static CalendarioDeLaInstitucion Calendario(params string[] diasInhabiles)
        => new(
            HorarioDeAtencion.Crear([Tramo(1, "08:00", "13:00"), Tramo(2, "08:00", "13:00"), Tramo(5, "08:00", "13:00")]).Valor!,
            diasInhabiles.Select(d => DateOnly.Parse(d, CultureInfo.InvariantCulture)).ToHashSet());

    [Fact]
    public void Un_dia_inhabil_registrado_no_tiene_atencion_aunque_el_horario_diga_lo_contrario()
    {
        var calendario = Calendario("2026-12-07"); // lunes

        Assert.True(calendario.EsDiaInhabil(new DateOnly(2026, 12, 7)));
        Assert.False(calendario.HayAtencionEn(new DateOnly(2026, 12, 7)));
        Assert.True(calendario.HayAtencionEn(new DateOnly(2026, 12, 14))); // otro lunes
    }

    [Fact]
    public void Un_dia_sin_tramos_no_tiene_atencion()
    {
        var calendario = Calendario();

        Assert.False(calendario.HayAtencionEn(new DateOnly(2026, 12, 9))); // miércoles
        Assert.False(calendario.HayAtencionEn(new DateOnly(2026, 12, 12))); // sábado
    }

    [Theory]
    [InlineData("2026-12-07T08:00:00", true)]
    [InlineData("2026-12-07T07:59:00", false)]
    [InlineData("2026-12-07T12:59:00", true)]
    [InlineData("2026-12-07T13:00:00", false)]
    [InlineData("2026-12-09T09:00:00", false)] // miércoles sin tramos
    public void Esta_abierto_segun_la_hora_de_Lima_del_instante_UTC(string horaDeLima, bool esperado)
    {
        Assert.Equal(esperado, Calendario().EstaAbierto(UtcDeLima(horaDeLima)));
    }

    [Fact]
    public void Un_instante_de_un_dia_inhabil_no_esta_abierto_y_se_decide_con_la_fecha_de_Lima_no_la_de_UTC()
    {
        var calendario = Calendario("2026-12-07");

        Assert.False(calendario.EstaAbierto(UtcDeLima("2026-12-07T09:00:00")));
        // 23:30 del domingo 6 en Lima es 04:30 UTC del lunes 7: el día de Lima manda.
        Assert.False(calendario.EstaAbierto(UtcDeLima("2026-12-06T23:30:00")));
        Assert.True(Calendario().EstaAbierto(UtcDeLima("2026-12-07T09:00:00")));
    }

    [Fact]
    public void Una_institucion_sin_configurar_no_tiene_ni_tramos_ni_dias_inhabiles()
    {
        var vacio = CalendarioDeLaInstitucion.SinConfigurar;

        Assert.Empty(vacio.Horario.Tramos);
        Assert.False(vacio.EsDiaInhabil(new DateOnly(2026, 12, 25)));
        Assert.False(vacio.EstaAbierto(UtcDeLima("2026-12-07T09:00:00")));
    }
}
