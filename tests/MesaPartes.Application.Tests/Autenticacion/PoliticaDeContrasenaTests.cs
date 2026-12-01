using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Compartido;

namespace MesaPartes.Application.Tests.Autenticacion;

/// <summary>T062 (FR-007, R-06): 12 a 128 caracteres, fuera de la lista de comunes, sin contener el DNI y sin reglas de composición.</summary>
public sealed class PoliticaDeContrasenaTests
{
    private const string Dni = "45678912";

    private static readonly PoliticaDeContrasena Politica = new(new SeguridadOptions(), new HashSet<string>(StringComparer.Ordinal)
    {
        "123456789012", "password1234", "qwertyuiopas",
    });

    [Theory]
    [InlineData("una frase larga y sencilla")]
    [InlineData("abcdefghijkl")] // solo minúsculas: sin reglas de composición
    [InlineData("ABCDEFGHIJKL")]
    [InlineData("pass-word-1234")]
    public void Acepta_una_contrasena_larga_aunque_no_cumpla_reglas_de_composicion(string contrasena)
    {
        Assert.Empty(Politica.Validar(contrasena, Dni));
    }

    [Theory]
    [InlineData("")]
    [InlineData("corta")]
    [InlineData("12345678901")] // 11 caracteres
    public void Rechaza_menos_de_12_caracteres(string contrasena)
    {
        Assert.Contains("contrasena_corta", Politica.Validar(contrasena, Dni));
    }

    [Fact]
    public void El_limite_superior_es_de_128_caracteres()
    {
        Assert.Empty(Politica.Validar(new string('a', 120) + "bcdefghi", Dni)); // 128
        Assert.Contains("contrasena_larga", Politica.Validar(new string('a', 129), Dni));
    }

    [Theory]
    [InlineData("123456789012")]
    [InlineData("PASSWORD1234")]
    [InlineData("  qwertyuiopas")]
    public void Rechaza_las_contrasenas_comunes_sin_distinguir_mayusculas(string contrasena)
    {
        Assert.Contains("contrasena_comun", Politica.Validar(contrasena, Dni));
    }

    [Theory]
    [InlineData("mi clave 45678912 segura")]
    [InlineData("45678912abcdefgh")]
    [InlineData("abcdefgh45678912")]
    public void Rechaza_las_contrasenas_que_contienen_el_dni(string contrasena)
    {
        Assert.Contains("contrasena_con_dni", Politica.Validar(contrasena, Dni));
    }

    [Fact]
    public void Sin_dni_conocido_solo_se_aplican_las_demas_reglas()
    {
        Assert.Empty(Politica.Validar("mi clave 45678912 segura", null));
    }

    [Fact]
    public void Devuelve_todos_los_errores_a_la_vez()
    {
        var errores = Politica.Validar("45678912", Dni);

        Assert.Contains("contrasena_corta", errores);
        Assert.Contains("contrasena_con_dni", errores);
    }

    [Fact]
    public void La_lista_de_comunes_del_recurso_incluida_se_carga_y_rechaza_una_contrasena_conocida()
    {
        var politica = new PoliticaDeContrasena(new SeguridadOptions(), ListaDeContrasenasComunes.Cargar());

        Assert.Contains("contrasena_comun", politica.Validar("1q2w3e4r5t6y", Dni));
        Assert.Empty(politica.Validar("una frase larga y sencilla", Dni));
    }

    [Fact]
    public void Las_longitudes_salen_de_SeguridadOptions()
    {
        var politica = new PoliticaDeContrasena(
            new SeguridadOptions { LongitudMinimaDeContrasena = 8, LongitudMaximaDeContrasena = 10 }, new HashSet<string>());

        Assert.Empty(politica.Validar("abcdefgh", null));
        Assert.Contains("contrasena_larga", politica.Validar("abcdefghijk", null));
    }
}
