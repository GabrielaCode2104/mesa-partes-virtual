using System.Globalization;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;

namespace MesaPartes.Domain.Tests.Configuracion;

/// <summary>T118 (FR-031, R-18): los días inhábiles no admiten fechas pasadas, contadas con el día actual en America/Lima.</summary>
public sealed class DiaInhabilTests
{
    private static readonly DateOnly Hoy = new(2026, 12, 4);

    [Fact]
    public void Una_fecha_futura_con_motivo_es_valida()
    {
        var resultado = DiaInhabil.Crear(new DateOnly(2026, 12, 25), "Navidad", Hoy);

        Assert.True(resultado.EsExito);
        Assert.Equal(new DateOnly(2026, 12, 25), resultado.Valor!.Fecha);
        Assert.Equal("Navidad", resultado.Valor.Motivo);
    }

    [Fact]
    public void Hoy_cuenta_como_fecha_valida()
    {
        Assert.True(DiaInhabil.Crear(Hoy, "Día no laborable", Hoy).EsExito);
    }

    [Fact]
    public void Una_fecha_pasada_se_rechaza_con_fecha_pasada()
    {
        var resultado = DiaInhabil.Crear(Hoy.AddDays(-1), "Ayer", Hoy);

        Assert.True(resultado.EsFallo);
        Assert.Equal("fecha_pasada", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.Validacion, resultado.Error.Tipo);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("ab")]
    public void El_motivo_es_obligatorio_y_tiene_al_menos_3_caracteres(string? motivo)
    {
        var resultado = DiaInhabil.Crear(Hoy.AddDays(5), motivo, Hoy);

        Assert.True(resultado.EsFallo);
        Assert.Equal("validacion", resultado.Error!.Codigo);
    }

    [Fact]
    public void El_motivo_no_pasa_de_150_caracteres_y_se_recorta_en_los_extremos()
    {
        Assert.True(DiaInhabil.Crear(Hoy.AddDays(5), new string('a', 150), Hoy).EsExito);
        Assert.True(DiaInhabil.Crear(Hoy.AddDays(5), new string('a', 151), Hoy).EsFallo);
        Assert.Equal("Feriado", DiaInhabil.Crear(Hoy.AddDays(5), "  Feriado  ", Hoy).Valor!.Motivo);
    }

    [Fact]
    public void Un_dia_pasado_no_se_puede_editar_ni_eliminar_y_uno_de_hoy_o_futuro_si()
    {
        Assert.False(DiaInhabil.PuedeModificarse(Hoy.AddDays(-1), Hoy));
        Assert.True(DiaInhabil.PuedeModificarse(Hoy, Hoy));
        Assert.True(DiaInhabil.PuedeModificarse(Hoy.AddDays(30), Hoy));
    }

    // R-18: «hoy» es el día calendario en America/Lima (UTC-5, sin horario de verano), no el día UTC.
    [Theory]
    [InlineData("2026-12-04T04:59:00Z", "2026-12-03")] // 23:59 del 3 en Lima
    [InlineData("2026-12-04T05:00:00Z", "2026-12-04")] // 00:00 del 4 en Lima
    [InlineData("2026-12-04T23:30:00Z", "2026-12-04")] // 18:30 del 4 en Lima
    [InlineData("2026-12-05T04:59:59Z", "2026-12-04")]
    public void Hoy_se_cuenta_con_el_reloj_simulado_en_America_Lima(string instanteUtc, string esperado)
    {
        var reloj = new RelojFijo(DateTimeOffset.Parse(instanteUtc, CultureInfo.InvariantCulture));

        Assert.Equal(DateOnly.Parse(esperado, CultureInfo.InvariantCulture), CalendarioDeLima.Hoy(reloj));
    }

    [Fact]
    public void Con_el_reloj_pasada_la_medianoche_de_lima_la_fecha_de_ayer_deja_de_ser_valida()
    {
        var antes = CalendarioDeLima.Hoy(new RelojFijo(DateTimeOffset.Parse("2026-12-04T04:59:00Z", CultureInfo.InvariantCulture)));
        var despues = CalendarioDeLima.Hoy(new RelojFijo(DateTimeOffset.Parse("2026-12-04T05:01:00Z", CultureInfo.InvariantCulture)));
        var fecha = new DateOnly(2026, 12, 3);

        Assert.True(DiaInhabil.Crear(fecha, "Paro", antes).EsExito);
        Assert.Equal("fecha_pasada", DiaInhabil.Crear(fecha, "Paro", despues).Error!.Codigo);
    }

    private sealed class RelojFijo(DateTimeOffset ahora) : IReloj
    {
        public DateTimeOffset AhoraUtc => ahora;
    }
}
