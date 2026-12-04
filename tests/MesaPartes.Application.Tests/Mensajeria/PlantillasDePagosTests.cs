using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Pagos;
using MesaPartes.Infrastructure.Mensajeria;

namespace MesaPartes.Application.Tests.Mensajeria;

/// <summary>
/// T369 (enmienda 9, FR-283): el aviso de pago aprobado habla de la «constancia de pago», nunca de «comprobante», que en el Perú
/// es término de la SUNAT.
/// </summary>
public sealed class PlantillasDePagosTests
{
    private static readonly Dictionary<string, string> Parametros = new()
    {
        ["numero"] = "2026-000001",
        ["tramite"] = "Constancia de estudios",
        ["institucion"] = "Colegio Los Andes",
        ["monto"] = "15.00",
    };

    [Theory]
    [InlineData(CanalDeMensaje.Correo)]
    [InlineData(CanalDeMensaje.Sms)]
    public void El_aviso_de_pago_aprobado_no_dice_comprobante(CanalDeMensaje canal)
    {
        var mensaje = PlantillasDeMensajes.Renderizar(PlantillasDePagos.PagoAprobado, canal, Parametros);

        Assert.DoesNotContain("comprobante", mensaje.Asunto + mensaje.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("15.00", mensaje.Texto, StringComparison.Ordinal);
    }

    [Fact]
    public void El_correo_de_pago_aprobado_remite_a_la_constancia_de_pago_en_la_casilla()
    {
        var mensaje = PlantillasDeMensajes.Renderizar(PlantillasDePagos.PagoAprobado, CanalDeMensaje.Correo, Parametros);

        Assert.Contains("constancia de pago en su casilla", mensaje.Texto, StringComparison.Ordinal);
    }

    [Fact]
    public void El_correo_de_pago_aprobado_dice_la_constancia_con_el_articulo_femenino()
    {
        // T390 (RNF-29): «constancia» es femenino.
        var mensaje = PlantillasDeMensajes.Renderizar(PlantillasDePagos.PagoAprobado, CanalDeMensaje.Correo, Parametros);

        Assert.DoesNotContain("el constancia", mensaje.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("la constancia de pago en su casilla", mensaje.Texto, StringComparison.Ordinal);
    }
}
