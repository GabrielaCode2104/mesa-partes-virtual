using System.Security.Cryptography;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Instituciones;

namespace MesaPartes.Application.Tests.Almacenamiento;

/// <summary>T081 (R-09): la clave de objeto <c>instituciones/{institucion_id}/logotipo/{sha256}.{ext}</c> y la URL pública.</summary>
public class ClavesDeLogotipoTests
{
    private static readonly Guid Institucion = Guid.Parse("0197a000-0000-7000-8000-00000000000a");
    private static readonly string Hash = new('a', 64);

    [Fact]
    public void La_clave_lleva_la_institucion_el_hash_y_la_extension_del_formato()
    {
        var png = Imagenes.Png(100, 100);
        var informacion = Logotipo.Validar(png).Valor;

        var clave = ClavesDeLogotipo.DeContenido(Institucion, png, informacion);

        Assert.Equal($"instituciones/{Institucion:D}/logotipo/{Convert.ToHexStringLower(SHA256.HashData(png))}.png", clave);
        Assert.True(ClavesDeLogotipo.EsValida(clave));
    }

    [Theory]
    [InlineData("png")]
    [InlineData("jpg")]
    [InlineData("webp")]
    public void Acepta_las_tres_extensiones_permitidas(string extension)
    {
        Assert.True(ClavesDeLogotipo.EsValida(ClavesDeLogotipo.Construir(Institucion, Hash, extension)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("instituciones/x/logotipo/abc.png")]
    [InlineData("otra/0197a000-0000-7000-8000-00000000000a/logotipo/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.png")]
    [InlineData("instituciones/0197a000-0000-7000-8000-00000000000a/logotipo/AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA.png")]
    [InlineData("instituciones/0197a000-0000-7000-8000-00000000000a/logotipo/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.svg")]
    [InlineData("instituciones/0197a000-0000-7000-8000-00000000000a/logotipo/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.png/extra")]
    public void Rechaza_una_clave_que_no_es_de_un_logotipo(string? clave)
    {
        Assert.False(ClavesDeLogotipo.EsValida(clave));
    }

    [Fact]
    public void Construir_con_una_extension_o_un_hash_invalidos_lanza_una_excepcion()
    {
        Assert.Throws<ArgumentException>(() => ClavesDeLogotipo.Construir(Institucion, Hash, "svg"));
        Assert.Throws<ArgumentException>(() => ClavesDeLogotipo.Construir(Institucion, "corto", "png"));
    }

    [Fact]
    public void La_URL_publica_es_https_en_el_dominio_estatico()
    {
        var clave = ClavesDeLogotipo.Construir(Institucion, Hash, "png");

        Assert.Equal($"https://static.mesadepartesvirtual.win/{clave}", ClavesDeLogotipo.UrlPublica("MesaDePartesVirtual.win", clave));
    }

    [Fact]
    public void La_URL_publica_de_una_clave_invalida_lanza_una_excepcion()
    {
        Assert.Throws<ArgumentException>(() => ClavesDeLogotipo.UrlPublica("mesadepartesvirtual.win", "../x"));
    }
}
