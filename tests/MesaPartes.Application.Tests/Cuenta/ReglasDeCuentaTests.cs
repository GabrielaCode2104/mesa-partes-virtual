using MesaPartes.Application.Cuenta;

namespace MesaPartes.Application.Tests.Cuenta;

/// <summary>T112 (FR-045): el DNI se muestra enmascarado, con solo los cuatro últimos dígitos.</summary>
public sealed class ReglasDeCuentaTests
{
    [Theory]
    [InlineData("45678912", "****8912")]
    [InlineData("12345", "*2345")]
    [InlineData("1234", "****")]
    [InlineData("12", "**")]
    [InlineData("", "")]
    public void El_dni_se_enmascara_dejando_los_cuatro_ultimos_digitos(string dni, string esperado)
    {
        Assert.Equal(esperado, ReglasDeCuenta.EnmascararDni(dni));
    }

    [Fact]
    public void El_dni_enmascarado_conserva_la_longitud_y_no_revela_los_primeros_digitos()
    {
        var enmascarado = ReglasDeCuenta.EnmascararDni("45678912");

        Assert.Equal(8, enmascarado.Length);
        Assert.DoesNotContain("4567", enmascarado, StringComparison.Ordinal);
    }
}
