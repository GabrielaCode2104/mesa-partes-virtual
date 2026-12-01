using MesaPartes.Infrastructure.Cifrado;

namespace MesaPartes.Application.Tests.Cifrado;

/// <summary>
/// Pruebas del índice ciego HMAC-SHA256 con clave por institución (T041, FR-034, R-05). Deben fallar hasta que T042
/// exista <see cref="CalculadorDeIndiceCiego"/> en <c>MesaPartes.Infrastructure.Cifrado</c>.
/// </summary>
public class IndiceCiegoTests
{
    private static readonly Guid InstitucionA = Guid.CreateVersion7();
    private static readonly Guid InstitucionB = Guid.CreateVersion7();

    private readonly ProveedorDeClavesDePrueba _claves = new();

    private CalculadorDeIndiceCiego Crear(ContextoDePrueba contexto) => new(_claves, contexto);

    [Fact]
    public void El_indice_es_determinista_dentro_de_una_institucion()
    {
        var calculador = Crear(ContextoDePrueba.DeInstitucion(InstitucionA));

        Assert.Equal(calculador.DeDni("45678912"), calculador.DeDni("45678912"));
        Assert.Equal(calculador.DeCorreo("rosa@ejemplo.pe"), calculador.DeCorreo("rosa@ejemplo.pe"));
    }

    [Fact]
    public void El_mismo_dni_produce_indices_distintos_en_instituciones_distintas()
    {
        var deA = Crear(ContextoDePrueba.DeInstitucion(InstitucionA));
        var deB = Crear(ContextoDePrueba.DeInstitucion(InstitucionB));

        Assert.NotEqual(deA.DeDni("45678912"), deB.DeDni("45678912"));
    }

    [Fact]
    public void El_indice_de_plataforma_es_distinto_del_de_cualquier_institucion()
    {
        var plataforma = Crear(ContextoDePrueba.DePlataforma());
        var deA = Crear(ContextoDePrueba.DeInstitucion(InstitucionA));

        Assert.NotEqual(plataforma.DeDni("45678912"), deA.DeDni("45678912"));
    }

    [Fact]
    public void Valores_distintos_producen_indices_distintos()
    {
        var calculador = Crear(ContextoDePrueba.DeInstitucion(InstitucionA));

        Assert.NotEqual(calculador.DeDni("45678912"), calculador.DeDni("45678913"));
    }

    [Fact]
    public void El_dominio_separa_los_indices_de_un_mismo_valor()
    {
        var calculador = Crear(ContextoDePrueba.DeInstitucion(InstitucionA));

        Assert.NotEqual(calculador.Calcular("dni", "12345678"), calculador.Calcular("correo", "12345678"));
    }

    [Theory]
    [InlineData("45678912", "45 678 912")]
    [InlineData("45678912", "45-678-912")]
    [InlineData("45678912", " 45678912 ")]
    public void El_dni_se_normaliza_a_solo_digitos(string esperado, string escrito)
    {
        var calculador = Crear(ContextoDePrueba.DeInstitucion(InstitucionA));

        Assert.Equal(calculador.DeDni(esperado), calculador.DeDni(escrito));
    }

    [Theory]
    [InlineData("rosa@ejemplo.pe", "ROSA@Ejemplo.PE")]
    [InlineData("rosa@ejemplo.pe", "  rosa@ejemplo.pe ")]
    public void El_correo_se_normaliza_a_minusculas_sin_espacios(string esperado, string escrito)
    {
        var calculador = Crear(ContextoDePrueba.DeInstitucion(InstitucionA));

        Assert.Equal(calculador.DeCorreo(esperado), calculador.DeCorreo(escrito));
    }

    [Fact]
    public void El_indice_es_un_texto_base64url_sin_relleno_apto_como_nombre_de_usuario()
    {
        var calculador = Crear(ContextoDePrueba.DeInstitucion(InstitucionA));

        var indice = calculador.DeDni("45678912");

        Assert.Equal(43, indice.Length); // 32 bytes en base64url sin relleno
        Assert.All(indice, c => Assert.True(char.IsAsciiLetterOrDigit(c) || c is '-' or '_'));
    }

    [Fact]
    public void Sin_institucion_fijada_ni_ambito_de_plataforma_se_falla_cerrado()
    {
        var calculador = Crear(ContextoDePrueba.SinFijar());

        Assert.Throws<InvalidOperationException>(() => calculador.DeDni("45678912"));
    }
}
