using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;

namespace MesaPartes.Domain.Tests.Instituciones;

/// <summary>T074 (FR-002): formato y nombres reservados del subdominio de una institución.</summary>
public class SubdominioTests
{
    [Theory]
    [InlineData("colegio-a")]
    [InlineData("abc")]
    [InlineData("a1b")]
    [InlineData("san-martin-2026")]
    [InlineData("123")]
    public void Acepta_un_subdominio_con_formato_valido(string valor)
    {
        var resultado = Subdominio.Validar(valor);

        Assert.True(resultado.EsExito);
        Assert.Equal(valor, resultado.Valor);
    }

    [Fact]
    public void Acepta_el_largo_minimo_y_el_maximo()
    {
        Assert.True(Subdominio.Validar(new string('a', 3)).EsExito);
        Assert.True(Subdominio.Validar(new string('a', 30)).EsExito);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ab")]
    [InlineData("-abc")]
    [InlineData("abc-")]
    [InlineData("a_b_c")]
    [InlineData("co legio")]
    [InlineData("colegio.a")]
    [InlineData("colégio")]
    [InlineData("colegio/a")]
    public void Rechaza_un_subdominio_con_formato_invalido(string? valor)
    {
        var resultado = Subdominio.Validar(valor);

        Assert.True(resultado.EsFallo);
        Assert.Equal("validacion", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.Validacion, resultado.Error.Tipo);
    }

    [Fact]
    public void Rechaza_un_subdominio_de_mas_de_30_caracteres()
    {
        var resultado = Subdominio.Validar(new string('a', 31));

        Assert.True(resultado.EsFallo);
        Assert.Equal("validacion", resultado.Error!.Codigo);
    }

    [Theory]
    [InlineData("www")]
    [InlineData("api")]
    [InlineData("admin")]
    [InlineData("app")]
    [InlineData("mail")]
    [InlineData("static")]
    [InlineData("status")]
    [InlineData("correo")] // subdominio de envío de Resend (enmienda 27 del módulo 2, P161)
    public void Rechaza_cada_nombre_reservado(string reservado)
    {
        var resultado = Subdominio.Validar(reservado);

        Assert.True(resultado.EsFallo);
        Assert.Equal("subdominio_reservado", resultado.Error!.Codigo);
        Assert.True(Subdominio.EsReservado(reservado));
    }

    [Fact]
    public void Los_nombres_reservados_son_exactamente_los_ocho_de_FR_002()
    {
        Assert.Equal(
            ["admin", "api", "app", "correo", "mail", "static", "status", "www"],
            Subdominio.NombresReservados.OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact]
    public void Un_nombre_que_solo_contiene_un_reservado_no_lo_es()
    {
        Assert.True(Subdominio.Validar("api-colegio").EsExito);
        Assert.True(Subdominio.Validar("mi-admin").EsExito);
        Assert.False(Subdominio.EsReservado("api-colegio"));
    }

    [Fact]
    public void Normaliza_a_minusculas_y_quita_espacios_de_los_extremos()
    {
        var resultado = Subdominio.Validar("  Colegio-A ");

        Assert.True(resultado.EsExito);
        Assert.Equal("colegio-a", resultado.Valor);
    }

    [Theory]
    [InlineData("WWW")]
    [InlineData("Admin")]
    public void El_reservado_se_detecta_sin_importar_mayusculas(string valor)
    {
        Assert.Equal("subdominio_reservado", Subdominio.Validar(valor).Error!.Codigo);
        Assert.True(Subdominio.EsReservado(valor));
    }

    [Fact]
    public void Un_valor_nulo_no_es_reservado()
    {
        Assert.False(Subdominio.EsReservado(null));
    }
}
