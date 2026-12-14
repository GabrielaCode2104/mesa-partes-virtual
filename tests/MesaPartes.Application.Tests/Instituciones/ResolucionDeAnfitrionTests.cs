using MesaPartes.Application.Instituciones;
using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Tests.Instituciones;

public class ResolucionDeAnfitrionTests
{
    private const string Dominio = "mesadepartesvirtual.win";

    private static readonly AnalizadorDeAnfitrion Analizador = new(Dominio);

    [Theory]
    [InlineData("unmsm.mesadepartesvirtual.win", "unmsm")]
    [InlineData("UNMSM.MesaDePartesVirtual.WIN", "unmsm")]
    [InlineData("unmsm.mesadepartesvirtual.win:443", "unmsm")]
    [InlineData("unmsm.mesadepartesvirtual.win.", "unmsm")]
    [InlineData("  unmsm.mesadepartesvirtual.win  ", "unmsm")]
    [InlineData("colegio-san-juan.mesadepartesvirtual.win", "colegio-san-juan")]
    [InlineData("abc.mesadepartesvirtual.win", "abc")]
    [InlineData("a1b.mesadepartesvirtual.win", "a1b")]
    public void Un_subdominio_valido_resuelve_una_posible_institucion(string anfitrion, string esperado)
    {
        var resultado = Analizador.Analizar(anfitrion);

        Assert.True(resultado.EsExito);
        Assert.Equal(TipoDeAnfitrion.Institucion, resultado.Valor.Tipo);
        Assert.Equal(esperado, resultado.Valor.Subdominio);
    }

    [Theory]
    [InlineData("admin.mesadepartesvirtual.win")]
    [InlineData("ADMIN.mesadepartesvirtual.win:8443")]
    public void El_subdominio_admin_es_el_acceso_de_la_plataforma(string anfitrion)
    {
        var resultado = Analizador.Analizar(anfitrion);

        Assert.True(resultado.EsExito);
        Assert.Equal(TipoDeAnfitrion.Plataforma, resultado.Valor.Tipo);
        Assert.Null(resultado.Valor.Subdominio);
    }

    [Theory]
    [InlineData("www")]
    [InlineData("api")]
    [InlineData("app")]
    [InlineData("mail")]
    [InlineData("static")]
    [InlineData("status")]
    public void Los_nombres_reservados_no_resuelven_institucion(string reservado)
    {
        var resultado = Analizador.Analizar($"{reservado}.{Dominio}");

        Assert.True(resultado.EsExito);
        Assert.Equal(TipoDeAnfitrion.NoResuelve, resultado.Valor.Tipo);
        Assert.Null(resultado.Valor.Subdominio);
    }

    [Fact]
    public void La_lista_de_nombres_reservados_es_la_de_FR_002()
    {
        Assert.Equal(
            ["admin", "api", "app", "correo", "mail", "static", "status", "www"],
            AnalizadorDeAnfitrion.NombresReservados.OrderBy(n => n, StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("ab")]               // menos de 3 caracteres
    [InlineData("-abc")]             // guion al inicio
    [InlineData("abc-")]             // guion al final
    [InlineData("abcdefghijklmnopqrstuvwxyz12345")] // 31 caracteres
    public void Un_subdominio_con_formato_invalido_no_resuelve_institucion(string subdominio)
    {
        var resultado = Analizador.Analizar($"{subdominio}.{Dominio}");

        // Un nombre mal formado nunca puede ser una institución: se trata como inexistente, no como error del anfitrión.
        Assert.True(resultado.EsExito);
        Assert.Equal(TipoDeAnfitrion.NoResuelve, resultado.Valor.Tipo);
    }

    [Fact]
    public void Un_subdominio_de_30_caracteres_es_valido()
    {
        var subdominio = new string('a', 30);

        var resultado = Analizador.Analizar($"{subdominio}.{Dominio}");

        Assert.Equal(TipoDeAnfitrion.Institucion, resultado.Valor.Tipo);
    }

    [Fact]
    public void El_dominio_sin_subdominio_no_resuelve_institucion()
    {
        var resultado = Analizador.Analizar(Dominio);

        Assert.True(resultado.EsExito);
        Assert.Equal(TipoDeAnfitrion.NoResuelve, resultado.Valor.Tipo);
    }

    [Theory]
    [InlineData("unmsm.otrodominio.com")]
    [InlineData("unmsm.mesadepartesvirtual.com")]
    [InlineData("unmsm.mesadepartesvirtual.win.evil.com")]
    [InlineData("evilmesadepartesvirtual.win")]
    [InlineData("unmsm-mesadepartesvirtual.win")]
    [InlineData("localhost")]
    [InlineData("127.0.0.1")]
    [InlineData("a.b.mesadepartesvirtual.win")]
    [InlineData("unmsm..mesadepartesvirtual.win")]
    [InlineData("unmsm.mesadepartesvirtual.win,evil.com")]
    [InlineData("unmsm.mesadepartesvirtual.win:")]
    [InlineData("unmsm.mesadepartesvirtual.win:abc")]
    [InlineData("[::1]")]
    [InlineData("unmsm.mesadepartesvirtual.win/ruta")]
    [InlineData("unm sm.mesadepartesvirtual.win")]
    [InlineData("unm_sm.mesadepartesvirtual.win")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Un_anfitrion_ajeno_o_mal_formado_se_rechaza(string? anfitrion)
    {
        var resultado = Analizador.Analizar(anfitrion);

        Assert.True(resultado.EsFallo);
        Assert.Equal(AnalizadorDeAnfitrion.CodigoAnfitrionInvalido, resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.Validacion, resultado.Error.Tipo);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("con espacio.win")]
    [InlineData(".win")]
    [InlineData("a..win")]
    public void Un_dominio_base_invalido_se_rechaza_al_crear_el_analizador(string dominio)
    {
        Assert.ThrowsAny<ArgumentException>(() => new AnalizadorDeAnfitrion(dominio));
    }

    [Fact]
    public void El_dominio_base_se_normaliza_a_minusculas()
    {
        var analizador = new AnalizadorDeAnfitrion("  MesaDePartesVirtual.WIN. ");

        var resultado = analizador.Analizar("demo.mesadepartesvirtual.win");

        Assert.Equal("demo", resultado.Valor.Subdominio);
    }

    [Fact]
    public void Un_dominio_de_desarrollo_como_localhost_tambien_funciona()
    {
        var analizador = new AnalizadorDeAnfitrion("localhost");

        var resultado = analizador.Analizar("demo.localhost:5173");

        Assert.Equal(TipoDeAnfitrion.Institucion, resultado.Valor.Tipo);
        Assert.Equal("demo", resultado.Valor.Subdominio);
    }
}
