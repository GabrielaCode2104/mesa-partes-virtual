using MesaPartes.Application.Autenticacion;

namespace MesaPartes.Application.Tests.Autenticacion;

/// <summary>T111 (FR-020, RNF-16): el mensaje de bloqueo dice cuánto dura y cómo recuperar el acceso.</summary>
public sealed class MensajesDeAccesoTests
{
    [Fact]
    public void El_bloqueo_de_15_minutos_lo_dice_y_orienta_a_recuperar_la_contrasena()
    {
        var mensaje = MensajesDeAcceso.CuentaBloqueada(TimeSpan.FromMinutes(15));

        Assert.Contains("15 minutos", mensaje, StringComparison.Ordinal);
        Assert.Contains("¿Olvidó su contraseña?", mensaje, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, "1 minuto")]
    [InlineData(0.2, "1 minuto")]
    [InlineData(2, "2 minutos")]
    [InlineData(1.5, "2 minutos")]
    public void La_duracion_se_redondea_hacia_arriba_y_respeta_el_singular(double minutos, string esperado)
    {
        var mensaje = MensajesDeAcceso.CuentaBloqueada(TimeSpan.FromMinutes(minutos));

        Assert.Contains($"por {esperado} por", mensaje, StringComparison.Ordinal);
    }

    [Fact]
    public void El_mensaje_no_lleva_codigos_tecnicos()
    {
        var mensaje = MensajesDeAcceso.CuentaBloqueada(TimeSpan.FromMinutes(15));

        Assert.DoesNotContain("cuenta_bloqueada", mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain("423", mensaje, StringComparison.Ordinal);
    }
}
