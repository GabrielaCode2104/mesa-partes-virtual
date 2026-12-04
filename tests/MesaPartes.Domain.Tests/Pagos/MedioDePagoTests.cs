using MesaPartes.Domain.Pagos;

namespace MesaPartes.Domain.Tests.Pagos;

/// <summary>
/// T369 (enmienda 9, FR-283): el medio de pago que informa Mercado Pago se muestra en categorías simples, tarjeta, Yape, dinero en
/// cuenta de Mercado Pago u otro medio. Lo desconocido o vacío es «otro», nunca un código del proveedor.
/// </summary>
public sealed class MedioDePagoTests
{
    [Theory]
    [InlineData("credit_card", MedioDePago.Tarjeta)]
    [InlineData("debit_card", MedioDePago.Tarjeta)]
    [InlineData("prepaid_card", MedioDePago.Tarjeta)]
    [InlineData("yape", MedioDePago.Yape)]
    [InlineData("account_money", MedioDePago.DineroEnCuenta)]
    [InlineData("ticket", MedioDePago.Otro)]
    [InlineData("bank_transfer", MedioDePago.Otro)]
    [InlineData("algo_nuevo", MedioDePago.Otro)]
    [InlineData("", MedioDePago.Otro)]
    [InlineData(null, MedioDePago.Otro)]
    public void El_medio_de_Mercado_Pago_se_traduce_a_una_categoria_simple(string? medio, string esperado)
        => Assert.Equal(esperado, MedioDePago.Traducir(medio));

    [Theory]
    [InlineData("CREDIT_CARD")]
    [InlineData(" yape ")]
    public void La_traduccion_no_depende_de_mayusculas_ni_espacios(string medio)
        => Assert.NotEqual(MedioDePago.Otro, MedioDePago.Traducir(medio));

    [Fact]
    public void Las_categorias_son_las_cuatro_del_contrato()
        => Assert.Equal(["tarjeta", "yape", "dinero_en_cuenta", "otro"], MedioDePago.Todos);
}
