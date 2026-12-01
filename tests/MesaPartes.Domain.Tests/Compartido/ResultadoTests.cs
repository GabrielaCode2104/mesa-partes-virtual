using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Tests.Compartido;

public class ResultadoTests
{
    private static readonly ErrorDeDominio ErrorDePrueba = ErrorDeDominio.Conflicto("subdominio_repetido", "El subdominio ya está en uso.");

    [Fact]
    public void Un_exito_no_tiene_error()
    {
        var resultado = Resultado.Exito();

        Assert.True(resultado.EsExito);
        Assert.False(resultado.EsFallo);
        Assert.Null(resultado.Error);
    }

    [Fact]
    public void Un_fallo_conserva_su_error()
    {
        var resultado = Resultado.Fallo(ErrorDePrueba);

        Assert.True(resultado.EsFallo);
        Assert.False(resultado.EsExito);
        Assert.Same(ErrorDePrueba, resultado.Error);
    }

    [Fact]
    public void Un_exito_con_valor_lo_devuelve()
    {
        var resultado = Resultado.Exito(42);

        Assert.True(resultado.EsExito);
        Assert.Equal(42, resultado.Valor);
    }

    [Fact]
    public void Leer_el_valor_de_un_fallo_lanza_excepcion()
    {
        var resultado = Resultado.Fallo<int>(ErrorDePrueba);

        Assert.True(resultado.EsFallo);
        Assert.Same(ErrorDePrueba, resultado.Error);
        Assert.Throws<InvalidOperationException>(() => resultado.Valor);
    }

    [Fact]
    public void Un_fallo_exige_un_error()
    {
        Assert.Throws<ArgumentNullException>(() => Resultado.Fallo(null!));
        Assert.Throws<ArgumentNullException>(() => Resultado.Fallo<string>(null!));
    }

    [Theory]
    [InlineData(TipoDeError.Validacion)]
    [InlineData(TipoDeError.NoAutenticado)]
    [InlineData(TipoDeError.Prohibido)]
    [InlineData(TipoDeError.NoEncontrado)]
    [InlineData(TipoDeError.Conflicto)]
    public void Cada_fabrica_de_error_asigna_su_tipo(TipoDeError tipo)
    {
        var error = tipo switch
        {
            TipoDeError.Validacion => ErrorDeDominio.Validacion("dato_invalido", "Dato inválido."),
            TipoDeError.NoAutenticado => ErrorDeDominio.NoAutenticado("sin_sesion", "Falta iniciar sesión."),
            TipoDeError.Prohibido => ErrorDeDominio.Prohibido("sin_permiso", "No tiene permiso."),
            TipoDeError.NoEncontrado => ErrorDeDominio.NoEncontrado("no_existe", "No existe."),
            _ => ErrorDeDominio.Conflicto("repetido", "Ya existe."),
        };

        Assert.Equal(tipo, error.Tipo);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("Con-Mayusculas")]
    [InlineData("con espacio")]
    [InlineData("con-guion")]
    [InlineData("acentuación")]
    public void Un_codigo_de_error_invalido_se_rechaza(string codigo)
    {
        Assert.ThrowsAny<ArgumentException>(() => ErrorDeDominio.Validacion(codigo, "Mensaje."));
    }

    [Fact]
    public void Un_error_exige_mensaje()
    {
        Assert.ThrowsAny<ArgumentException>(() => ErrorDeDominio.Validacion("dato_invalido", " "));
    }
}
