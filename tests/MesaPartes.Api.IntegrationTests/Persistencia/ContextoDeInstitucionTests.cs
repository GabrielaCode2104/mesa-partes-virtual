using MesaPartes.Api.Middleware;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

public class ContextoDeInstitucionTests
{
    [Fact]
    public void Al_comienzo_no_hay_nada_fijado_y_leer_la_institucion_lanza_excepcion()
    {
        var contexto = new ContextoDeInstitucion();

        Assert.False(contexto.EstaFijado);
        Assert.False(contexto.EsPlataforma);
        var excepcion = Assert.Throws<InvalidOperationException>(() => contexto.InstitucionId);
        Assert.Contains("institución fijada", excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Con_una_institucion_fijada_se_devuelve_su_identificador()
    {
        var contexto = new ContextoDeInstitucion();
        var institucion = Guid.NewGuid();

        contexto.FijarInstitucion(institucion);

        Assert.True(contexto.EstaFijado);
        Assert.False(contexto.EsPlataforma);
        Assert.Equal(institucion, contexto.InstitucionId);
    }

    [Fact]
    public void El_ambito_de_plataforma_esta_fijado_pero_no_tiene_institucion()
    {
        var contexto = new ContextoDeInstitucion();

        contexto.FijarPlataforma();

        Assert.True(contexto.EstaFijado);
        Assert.True(contexto.EsPlataforma);
        Assert.Throws<InvalidOperationException>(() => contexto.InstitucionId);
    }

    [Fact]
    public void Fijar_una_institucion_sale_del_ambito_de_plataforma_y_al_reves()
    {
        var contexto = new ContextoDeInstitucion();
        var institucion = Guid.NewGuid();

        contexto.FijarPlataforma();
        contexto.FijarInstitucion(institucion);
        Assert.False(contexto.EsPlataforma);
        Assert.Equal(institucion, contexto.InstitucionId);

        contexto.FijarPlataforma();
        Assert.True(contexto.EsPlataforma);
        Assert.Throws<InvalidOperationException>(() => contexto.InstitucionId);
    }

    [Fact]
    public void Un_identificador_de_institucion_vacio_se_rechaza()
    {
        var contexto = new ContextoDeInstitucion();

        Assert.Throws<ArgumentException>(() => contexto.FijarInstitucion(Guid.Empty));
        Assert.False(contexto.EstaFijado);
    }
}
