using System.Security.Cryptography;
using MesaPartes.Infrastructure.Cifrado;

namespace MesaPartes.Application.Tests.Cifrado;

/// <summary>Pruebas de la envoltura con clave maestra local (T042, R-05).</summary>
public class EnvolturaLocalDeClaveMaestraTests
{
    private static readonly byte[] DatosAsociados = [1, 2, 3];

    [Fact]
    public void Envolver_y_desenvolver_devuelve_la_clave_original()
    {
        var envoltura = new EnvolturaLocalDeClaveMaestra(RandomNumberGenerator.GetBytes(32));
        var clave = RandomNumberGenerator.GetBytes(32);

        var envuelta = envoltura.Envolver(clave, DatosAsociados);

        Assert.NotEqual(clave, envuelta);
        Assert.Equal(clave, envoltura.Desenvolver(envuelta, DatosAsociados));
    }

    [Fact]
    public void Una_clave_envuelta_con_otra_clave_maestra_no_se_desenvuelve()
    {
        var envuelta = new EnvolturaLocalDeClaveMaestra(RandomNumberGenerator.GetBytes(32))
            .Envolver(RandomNumberGenerator.GetBytes(32), DatosAsociados);

        var otra = new EnvolturaLocalDeClaveMaestra(RandomNumberGenerator.GetBytes(32));

        Assert.ThrowsAny<CryptographicException>(() => otra.Desenvolver(envuelta, DatosAsociados));
    }

    [Fact]
    public void Los_datos_asociados_distintos_se_rechazan()
    {
        var envoltura = new EnvolturaLocalDeClaveMaestra(RandomNumberGenerator.GetBytes(32));
        var envuelta = envoltura.Envolver(RandomNumberGenerator.GetBytes(32), DatosAsociados);

        Assert.ThrowsAny<CryptographicException>(() => envoltura.Desenvolver(envuelta, [9]));
    }

    [Fact]
    public void La_clave_de_plataforma_es_estable_distinta_por_proposito_y_depende_de_la_clave_maestra()
    {
        var maestra = RandomNumberGenerator.GetBytes(32);
        var envoltura = new EnvolturaLocalDeClaveMaestra(maestra);

        Assert.Equal(envoltura.ClaveDePlataforma("datos"), new EnvolturaLocalDeClaveMaestra(maestra).ClaveDePlataforma("datos"));
        Assert.NotEqual(envoltura.ClaveDePlataforma("datos"), envoltura.ClaveDePlataforma("indice"));
        Assert.NotEqual(
            envoltura.ClaveDePlataforma("datos"),
            new EnvolturaLocalDeClaveMaestra(RandomNumberGenerator.GetBytes(32)).ClaveDePlataforma("datos"));
    }

    [Fact]
    public void Una_clave_maestra_de_tamano_incorrecto_se_rechaza()
    {
        Assert.Throws<ArgumentException>(() => new EnvolturaLocalDeClaveMaestra(new byte[16]));
    }

    [Fact]
    public void Desde_base64_acepta_una_clave_de_256_bits()
    {
        var valor = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        var envoltura = EnvolturaLocalDeClaveMaestra.DesdeBase64(valor);

        Assert.Equal(32, envoltura.ClaveDePlataforma("datos").Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no-es-base64!!")]
    [InlineData("AAAA")]
    public void Desde_base64_rechaza_un_valor_ausente_o_invalido_sin_revelarlo(string? valor)
    {
        var error = Assert.Throws<InvalidOperationException>(() => EnvolturaLocalDeClaveMaestra.DesdeBase64(valor));

        Assert.Contains(EnvolturaLocalDeClaveMaestra.NombreDeLaConfiguracion, error.Message, StringComparison.Ordinal);
        if (!string.IsNullOrEmpty(valor))
        {
            Assert.DoesNotContain(valor, error.Message, StringComparison.Ordinal);
        }
    }
}
