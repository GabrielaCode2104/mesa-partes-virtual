using System.Globalization;
using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Tests.Compartido;

/// <summary>
/// T206 (FR-203, FR-217, FR-219): el valor <c>Dinero</c> es un monto en soles, no negativo, con a lo sumo dos decimales y sin
/// redondeo; se compara por igualdad exacta con el monto que informa Mercado Pago.
/// </summary>
public class DineroTests
{
    [Theory]
    [InlineData("0", "0.00")]
    [InlineData("30", "30.00")]
    [InlineData("30.5", "30.50")]
    [InlineData("15.00", "15.00")]
    [InlineData("0.01", "0.01")]
    [InlineData("99999999.99", "99999999.99")]
    public void Un_monto_valido_se_crea_y_se_formatea_con_dos_decimales(string entrada, string esperado)
    {
        var resultado = Dinero.Crear(decimal.Parse(entrada, System.Globalization.CultureInfo.InvariantCulture));

        Assert.True(resultado.EsExito);
        Assert.Equal(esperado, resultado.Valor.ToString());
    }

    [Fact]
    public void El_formato_no_depende_de_la_cultura_del_hilo()
    {
        var anterior = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("es-PE");

            Assert.Equal("1234.50", Dinero.Crear(1234.5m).Valor.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = anterior;
        }
    }

    [Fact]
    public void Un_monto_negativo_se_rechaza()
    {
        var resultado = Dinero.Crear(-0.01m);

        Assert.True(resultado.EsFallo);
        Assert.Equal("monto_negativo", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.Validacion, resultado.Error.Tipo);
    }

    [Theory]
    [InlineData("30.001")]
    [InlineData("30.005")]
    [InlineData("0.999")]
    public void Un_monto_con_mas_de_dos_decimales_se_rechaza_y_nunca_se_redondea(string entrada)
    {
        var resultado = Dinero.Crear(decimal.Parse(entrada, System.Globalization.CultureInfo.InvariantCulture));

        Assert.True(resultado.EsFallo);
        Assert.Equal("monto_con_mas_de_dos_decimales", resultado.Error!.Codigo);
    }

    [Fact]
    public void Un_monto_que_no_cabe_en_numeric_10_2_se_rechaza()
    {
        var resultado = Dinero.Crear(100000000.00m);

        Assert.True(resultado.EsFallo);
        Assert.Equal("monto_demasiado_grande", resultado.Error!.Codigo);
    }

    [Fact]
    public void Cero_es_gratuito_y_cualquier_otro_monto_no()
    {
        Assert.True(Dinero.Cero.EsGratuito);
        Assert.Equal("0.00", Dinero.Cero.ToString());
        Assert.True(Dinero.Crear(0m).Valor.EsGratuito);
        Assert.False(Dinero.Crear(0.01m).Valor.EsGratuito);
    }

    [Fact]
    public void La_igualdad_es_exacta_y_no_depende_de_los_ceros_a_la_derecha()
    {
        var treinta = Dinero.Crear(30m).Valor;

        Assert.Equal(treinta, Dinero.Crear(30.00m).Valor);
        Assert.Equal(treinta, Dinero.Crear(30.0m).Valor);
        Assert.Equal(treinta.GetHashCode(), Dinero.Crear(30.00m).Valor.GetHashCode());
        Assert.NotEqual(treinta, Dinero.Crear(30.01m).Valor);
    }

    [Theory]
    [InlineData("30.00", "30", true)]
    [InlineData("30.00", "30.0", true)]
    [InlineData("30.00", "30.01", false)]
    [InlineData("30.00", "29.99", false)]
    [InlineData("30.00", "30.000001", false)]
    public void Coincide_con_compara_exactamente_con_el_monto_que_informa_Mercado_Pago(string costo, string informado, bool esperado)
    {
        var dinero = Dinero.Crear(decimal.Parse(costo, System.Globalization.CultureInfo.InvariantCulture)).Valor;

        Assert.Equal(esperado, dinero.CoincideCon(decimal.Parse(informado, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void El_monto_se_expone_como_decimal_para_enviarlo_a_la_pasarela()
    {
        Assert.Equal(30.5m, Dinero.Crear(30.5m).Valor.Monto);
    }
}
