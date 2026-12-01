using MesaPartes.Infrastructure.Cache;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Application.Tests.Cache;

/// <summary>
/// R-10 (P040): el prefijo de las claves de la caché distribuida es <c>mpv:{entorno}:</c>, con el nombre del entorno de la
/// aplicación normalizado, para que dos entornos que comparten un Redis no mezclen sus entradas.
/// </summary>
public class PrefijoDeCacheTests
{
    [Theory]
    [InlineData("Development", "mpv:development:")]
    [InlineData("Production", "mpv:production:")]
    [InlineData("pruebas", "mpv:pruebas:")]
    [InlineData("  Staging  ", "mpv:staging:")]
    [InlineData("nube-pruebas", "mpv:nube-pruebas:")]
    [InlineData("pruebas_2", "mpv:pruebas_2:")]
    public void El_prefijo_lleva_el_nombre_del_entorno_en_minusculas(string entorno, string esperado)
    {
        Assert.Equal(esperado, CacheConfiguracion.PrefijoDeInstancia(entorno));
    }

    [Theory]
    [InlineData("Pre producción", "mpv:pre-producci-n:")]
    [InlineData("a:b", "mpv:a-b:")]
    [InlineData("qa/1", "mpv:qa-1:")]
    [InlineData("a*b?", "mpv:a-b-:")]
    public void Los_caracteres_que_no_son_letras_digitos_guion_o_guion_bajo_se_cambian_por_un_guion(string entorno, string esperado)
    {
        Assert.Equal(esperado, CacheConfiguracion.PrefijoDeInstancia(entorno));
    }

    [Fact]
    public void El_nombre_del_entorno_no_puede_romper_el_prefijo_ni_colarse_en_otro_entorno()
    {
        // Un nombre con dos puntos o comodines no puede formar el prefijo de otro entorno ni un patrón de búsqueda de claves.
        Assert.Equal("mpv:pruebas-x:", CacheConfiguracion.PrefijoDeInstancia("pruebas:x"));
        Assert.NotEqual(CacheConfiguracion.PrefijoDeInstancia("pruebas"), CacheConfiguracion.PrefijoDeInstancia("pruebas:x"));
        Assert.DoesNotContain('*', CacheConfiguracion.PrefijoDeInstancia("pru*bas"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("---")]
    [InlineData(":::")]
    [InlineData("***")]
    public void Un_entorno_vacio_o_sin_ningun_caracter_valido_se_rechaza(string entorno)
    {
        Assert.ThrowsAny<ArgumentException>(() => CacheConfiguracion.PrefijoDeInstancia(entorno));
    }

    [Fact]
    public void Un_entorno_nulo_se_rechaza()
    {
        Assert.Throws<ArgumentNullException>(() => CacheConfiguracion.PrefijoDeInstancia(null!));
    }

    [Fact]
    public void Registrar_la_cache_valida_el_entorno_aunque_no_haya_Redis()
    {
        var servicios = new ServiceCollection();

        Assert.ThrowsAny<ArgumentException>(() => servicios.AgregarCacheDeInstitucion(null, " "));
        Assert.Throws<ArgumentNullException>(() => CacheConfiguracion.AgregarCacheDeInstitucion(null!, null, "pruebas"));
    }
}
