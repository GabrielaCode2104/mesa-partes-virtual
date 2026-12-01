using MesaPartes.Application.Cuenta;

namespace MesaPartes.Application.Tests.Cuenta;

/// <summary>T148 (FR-023, P063): el URI <c>otpauth</c> identifica la cuenta con el emisor de la institución o de la plataforma y el correo.</summary>
public sealed class ConstructorDeUriOtpauthTests
{
    private const string Clave = "VNGORMLPC4QXRLMNCDB7GQGPSA5ZO6Y6";

    [Fact]
    public void El_emisor_de_una_institucion_lleva_su_subdominio()
    {
        Assert.Equal("Mesa de Partes Virtual · losandes", ConstructorDeUriOtpauth.EmisorDeInstitucion("losandes"));
    }

    [Fact]
    public void El_emisor_de_la_plataforma_dice_Plataforma()
    {
        Assert.Equal("Mesa de Partes Virtual · Plataforma", ConstructorDeUriOtpauth.EmisorDePlataforma);
    }

    [Fact]
    public void La_etiqueta_es_emisor_dos_puntos_correo_y_el_parametro_issuer_repite_el_emisor_codificado()
    {
        var uri = ConstructorDeUriOtpauth.Construir("Mesa de Partes Virtual · losandes", "maria.quispe@gmail.com", Clave, 6, 30);

        Assert.Equal(
            "otpauth://totp/Mesa%20de%20Partes%20Virtual%20%C2%B7%20losandes:maria.quispe%40gmail.com" +
            $"?secret={Clave}&issuer=Mesa%20de%20Partes%20Virtual%20%C2%B7%20losandes&algorithm=SHA1&digits=6&period=30",
            uri);
    }

    [Fact]
    public void El_URI_se_puede_leer_de_vuelta_con_el_emisor_y_el_correo_originales()
    {
        var uri = new Uri(ConstructorDeUriOtpauth.Construir(ConstructorDeUriOtpauth.EmisorDePlataforma, "ana.torres@plataforma.pe", Clave, 6, 30));

        Assert.Equal("otpauth", uri.Scheme);
        Assert.Equal("Mesa de Partes Virtual · Plataforma:ana.torres@plataforma.pe", Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')));
        Assert.Contains("issuer=Mesa%20de%20Partes%20Virtual%20%C2%B7%20Plataforma", uri.Query, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a b&c=d")]
    [InlineData("ñandú@ejemplo.pe")]
    public void Los_caracteres_especiales_del_correo_y_del_emisor_van_codificados_y_no_rompen_los_parametros(string correo)
    {
        var uri = ConstructorDeUriOtpauth.Construir("Mesa de Partes Virtual · x&y=z", correo, Clave, 6, 30);

        var consulta = uri.Split('?') is [_, var parametros] ? parametros : throw new Xunit.Sdk.XunitException("El URI debe tener una sola consulta.");

        // Si algo no estuviera codificado, aparecerían más parámetros que estos cinco.
        Assert.Equal(["secret", "issuer", "algorithm", "digits", "period"], consulta.Split('&').Select(p => p.Split('=')[0]));
        Assert.DoesNotContain(" ", uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Sin_correo_o_sin_emisor_se_rechaza(string vacio)
    {
        Assert.Throws<ArgumentException>(() => ConstructorDeUriOtpauth.Construir("Mesa de Partes Virtual", vacio, Clave, 6, 30));
        Assert.Throws<ArgumentException>(() => ConstructorDeUriOtpauth.Construir(vacio, "a@b.pe", Clave, 6, 30));
    }
}
