using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;

namespace MesaPartes.Domain.Tests.Instituciones;

/// <summary>T074 (FR-006): color institucional #RRGGBB con contraste mínimo de 4,5:1 contra el pergamino (WCAG 2.1 AA).</summary>
public class ColorInstitucionalTests
{
    [Fact]
    public void El_pergamino_y_el_contraste_minimo_son_los_de_la_especificacion()
    {
        Assert.Equal("#F3EBDD", ColorInstitucional.Pergamino);
        Assert.Equal(4.5, ColorInstitucional.ContrasteMinimo);
    }

    [Fact]
    public void La_razon_de_contraste_usa_la_formula_de_WCAG()
    {
        Assert.Equal(21.0, ColorInstitucional.RazonDeContraste("#000000", "#FFFFFF"), 1);
        Assert.Equal(1.0, ColorInstitucional.RazonDeContraste("#336699", "#336699"), 5);
        // Ejemplos conocidos de WCAG: #767676 es el gris más claro que pasa 4,5:1 sobre blanco y #777777 no.
        Assert.InRange(ColorInstitucional.RazonDeContraste("#767676", "#FFFFFF"), 4.53, 4.55);
        Assert.InRange(ColorInstitucional.RazonDeContraste("#777777", "#FFFFFF"), 4.47, 4.49);
    }

    [Fact]
    public void La_razon_de_contraste_no_depende_del_orden_de_los_colores()
    {
        Assert.Equal(
            ColorInstitucional.RazonDeContraste("#1F3A5F", "#F3EBDD"),
            ColorInstitucional.RazonDeContraste("#F3EBDD", "#1F3A5F"),
            10);
    }

    [Theory]
    [InlineData("#1F3A5F")]
    [InlineData("#000000")]
    [InlineData("#5B2A86")]
    [InlineData("#7A1F1F")]
    public void Acepta_un_color_con_contraste_suficiente(string color)
    {
        var resultado = ColorInstitucional.Crear(color);

        Assert.True(resultado.EsExito);
        Assert.Equal(color, resultado.Valor.Valor);
        Assert.True(resultado.Valor.RazonDeContrasteConElPergamino >= 4.5);
    }

    [Theory]
    [InlineData("#F3EBDD")]
    [InlineData("#FFFFFF")]
    [InlineData("#FFFF00")]
    [InlineData("#C8B88A")]
    public void Rechaza_un_color_con_contraste_insuficiente(string color)
    {
        var resultado = ColorInstitucional.Crear(color);

        Assert.True(resultado.EsFallo);
        Assert.Equal("contraste_insuficiente", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.Validacion, resultado.Error.Tipo);
    }

    [Fact]
    public void Un_color_es_aceptado_si_y_solo_si_su_razon_llega_a_4_5()
    {
        for (var gris = 0; gris <= 255; gris++)
        {
            var color = $"#{gris:X2}{gris:X2}{gris:X2}";
            var razon = ColorInstitucional.RazonDeContraste(color, ColorInstitucional.Pergamino);

            Assert.Equal(razon >= 4.5, ColorInstitucional.Crear(color).EsExito);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("1F3A5F")]
    [InlineData("#1F3A5")]
    [InlineData("#1F3A5F0")]
    [InlineData("#GGGGGG")]
    [InlineData("rgb(0,0,0)")]
    [InlineData("#12 456")]
    public void Rechaza_un_formato_que_no_es_hexadecimal_de_seis_digitos(string? color)
    {
        var resultado = ColorInstitucional.Crear(color);

        Assert.True(resultado.EsFallo);
        Assert.Equal("validacion", resultado.Error!.Codigo);
    }

    [Fact]
    public void Normaliza_a_mayusculas_y_quita_espacios_de_los_extremos()
    {
        var resultado = ColorInstitucional.Crear("  #1f3a5f ");

        Assert.True(resultado.EsExito);
        Assert.Equal("#1F3A5F", resultado.Valor.Valor);
    }

    [Fact]
    public void La_razon_de_contraste_con_un_formato_invalido_lanza_una_excepcion()
    {
        Assert.Throws<ArgumentException>(() => ColorInstitucional.RazonDeContraste("azul", "#FFFFFF"));
    }
}
