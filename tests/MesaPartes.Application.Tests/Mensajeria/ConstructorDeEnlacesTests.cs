using MesaPartes.Application.Mensajeria;

namespace MesaPartes.Application.Tests.Mensajeria;

/// <summary>T053 (RNF-12): el token de un solo uso va siempre en el fragmento de la URL, nunca en la ruta ni en la consulta.</summary>
public sealed class ConstructorDeEnlacesTests
{
    private const string Token = "AbC123_-.~tokenDePrueba0987654321";

    private readonly ConstructorDeEnlaces _enlaces = new("mesadepartesvirtual.win");

    [Fact]
    public void El_enlace_de_invitacion_lleva_el_token_en_el_fragmento()
    {
        Assert.Equal(
            $"https://losandes.mesadepartesvirtual.win/invitacion#token={Token}",
            _enlaces.EnlaceDeInvitacion("losandes", Token));
    }

    [Fact]
    public void El_enlace_de_restablecimiento_lleva_el_token_en_el_fragmento()
    {
        Assert.Equal(
            $"https://losandes.mesadepartesvirtual.win/restablecer-contrasena#token={Token}",
            _enlaces.EnlaceDeRestablecimiento("losandes", Token));
    }

    [Fact]
    public void El_token_nunca_aparece_antes_del_fragmento()
    {
        foreach (var enlace in new[] { _enlaces.EnlaceDeInvitacion("losandes", Token), _enlaces.EnlaceDeRestablecimiento("losandes", Token) })
        {
            var uri = new Uri(enlace);
            Assert.DoesNotContain(Token, uri.AbsolutePath, StringComparison.Ordinal);
            Assert.Equal(string.Empty, uri.Query);
            Assert.Equal($"#token={Token}", uri.Fragment);
        }
    }

    [Fact]
    public void En_desarrollo_usa_http_el_dominio_local_y_el_puerto()
    {
        var local = new ConstructorDeEnlaces("mpv.localhost", "http", 5173);

        Assert.Equal($"http://losandes.mpv.localhost:5173/invitacion#token={Token}", local.EnlaceDeInvitacion("LosAndes", Token));
    }

    [Theory]
    [InlineData("")]
    [InlineData("los andes")]
    [InlineData("evil.com/")]
    [InlineData("a@b")]
    [InlineData("-malo")]
    [InlineData("a.b")]
    public void Un_subdominio_invalido_se_rechaza_para_que_no_cambie_el_anfitrion(string subdominio)
    {
        Assert.Throws<ArgumentException>(() => _enlaces.EnlaceDeInvitacion(subdominio, Token));
    }

    [Theory]
    [InlineData("")]
    [InlineData("corto")]
    [InlineData("token con espacios 1234567890")]
    [InlineData("token&otro=1234567890123456")]
    [InlineData("token#fragmento1234567890123")]
    [InlineData("token?consulta123456789012")]
    public void Un_token_con_caracteres_no_permitidos_o_demasiado_corto_se_rechaza(string token)
    {
        Assert.Throws<ArgumentException>(() => _enlaces.EnlaceDeRestablecimiento("losandes", token));
    }

    [Theory]
    [InlineData("ftp")]
    [InlineData("")]
    public void El_esquema_solo_puede_ser_https_o_http(string esquema)
    {
        Assert.Throws<ArgumentException>(() => new ConstructorDeEnlaces("mesadepartesvirtual.win", esquema));
    }

    [Theory]
    [InlineData("")]
    [InlineData("dominio con espacio")]
    [InlineData("a.com/ruta")]
    public void Un_dominio_base_invalido_se_rechaza(string dominio)
    {
        Assert.Throws<ArgumentException>(() => new ConstructorDeEnlaces(dominio));
    }
}
