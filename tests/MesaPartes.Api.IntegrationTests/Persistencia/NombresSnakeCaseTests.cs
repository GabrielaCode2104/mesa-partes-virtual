using MesaPartes.Infrastructure.Persistencia;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

public class NombresSnakeCaseTests
{
    [Theory]
    [InlineData("InstitucionId", "institucion_id")]
    [InlineData("Id", "id")]
    [InlineData("CreadoEn", "creado_en")]
    [InlineData("DniIdx", "dni_idx")]
    [InlineData("PK_Documentos", "pk_documentos")]
    [InlineData("IX_Usuarios_InstitucionId_DniIdx", "ix_usuarios_institucion_id_dni_idx")]
    [InlineData("URLBase", "url_base")]
    [InlineData("Codigo2Fa", "codigo2_fa")]
    [InlineData("ya_en_snake_case", "ya_en_snake_case")]
    [InlineData("", "")]
    public void Convierte_nombres_a_snake_case(string entrada, string esperado)
    {
        Assert.Equal(esperado, NombresSnakeCase.Convertir(entrada));
    }

    [Theory]
    [InlineData("InstitucionId")]
    [InlineData("PK_Documentos")]
    [InlineData("URLBase")]
    public void La_conversion_es_idempotente(string entrada)
    {
        var una = NombresSnakeCase.Convertir(entrada);

        Assert.Equal(una, NombresSnakeCase.Convertir(una));
    }

    [Fact]
    public void El_nombre_es_obligatorio()
    {
        Assert.Throws<ArgumentNullException>(() => NombresSnakeCase.Convertir(null!));
    }
}
