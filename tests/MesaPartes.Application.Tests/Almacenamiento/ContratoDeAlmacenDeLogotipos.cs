using System.Security.Cryptography;
using System.Text;
using MesaPartes.Application.Puertos;

namespace MesaPartes.Application.Tests.Almacenamiento;

/// <summary>Lo que una prueba necesita para inspeccionar un almacén de logotipos sin conocer su implementación.</summary>
public interface IEscenarioDeAlmacen : IAsyncDisposable
{
    IAlmacenDeLogotipos Almacen { get; }

    /// <summary>Contenido, tipo de contenido y <c>Cache-Control</c> del objeto guardado, o nulo si no existe.</summary>
    Task<ObjetoGuardado?> LeerAsync(string clave);

    /// <summary>Cantidad de objetos que hay en el almacén.</summary>
    int ObjetosGuardados { get; }

    /// <summary>Eliminaciones diferidas que pidió el almacén: clave y espera.</summary>
    IReadOnlyList<(string Clave, TimeSpan Espera)> EliminacionesProgramadas { get; }
}

public sealed record ObjetoGuardado(byte[] Contenido, string TipoDeContenido, string? ControlDeCache);

/// <summary>
/// T081 (FR-001, FR-003, FR-006, R-09): las reglas que cumple todo adaptador de <see cref="IAlmacenDeLogotipos"/>: clave por hash
/// del contenido, validación por firma de bytes, <c>Content-Type</c> fijado por el servidor, eliminación y limpieza diferida. La
/// reutilizan el adaptador falso y el de R2 (este con un servidor S3 en memoria detrás del SDK real).
/// </summary>
public abstract class ContratoDeAlmacenDeLogotipos
{
    protected const string Dominio = "mesadepartesvirtual.win";

    private static readonly Guid InstitucionA = Guid.Parse("0197a000-0000-7000-8000-00000000000a");
    private static readonly Guid InstitucionB = Guid.Parse("0197a000-0000-7000-8000-00000000000b");

    protected abstract IEscenarioDeAlmacen Crear();

    [Fact]
    public async Task Guardar_un_PNG_usa_una_clave_con_el_hash_del_contenido_y_su_extension()
    {
        await using var escenario = Crear();
        var png = Imagenes.Png(200, 200);

        var resultado = await escenario.Almacen.GuardarAsync(InstitucionA, png, TestContext.Current.CancellationToken);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        var hash = Convert.ToHexStringLower(SHA256.HashData(png));
        Assert.Equal($"instituciones/{InstitucionA:D}/logotipo/{hash}.png", resultado.Valor.Clave);
        Assert.Equal("image/png", resultado.Valor.TipoDeContenido);
        Assert.Equal((200, 200), (resultado.Valor.Ancho, resultado.Valor.Alto));
    }

    [Fact]
    public async Task El_objeto_se_guarda_con_el_contenido_el_tipo_fijado_por_el_servidor_y_cache_inmutable()
    {
        await using var escenario = Crear();
        var jpeg = Imagenes.Jpeg(120, 120);

        var resultado = await escenario.Almacen.GuardarAsync(InstitucionA, jpeg, TestContext.Current.CancellationToken);

        Assert.EndsWith(".jpg", resultado.Valor.Clave, StringComparison.Ordinal);
        var objeto = await escenario.LeerAsync(resultado.Valor.Clave);
        Assert.NotNull(objeto);
        Assert.Equal(jpeg, objeto.Contenido);
        Assert.Equal("image/jpeg", objeto.TipoDeContenido);
        Assert.Equal("public, max-age=31536000, immutable", objeto.ControlDeCache);
    }

    [Fact]
    public async Task Un_WebP_se_guarda_con_extension_webp()
    {
        await using var escenario = Crear();

        var resultado = await escenario.Almacen.GuardarAsync(InstitucionA, Imagenes.WebP(90, 90), TestContext.Current.CancellationToken);

        Assert.EndsWith(".webp", resultado.Valor.Clave, StringComparison.Ordinal);
        Assert.Equal("image/webp", (await escenario.LeerAsync(resultado.Valor.Clave))!.TipoDeContenido);
    }

    [Fact]
    public async Task El_mismo_contenido_da_la_misma_clave_y_otro_contenido_o_otra_institucion_dan_otra()
    {
        await using var escenario = Crear();
        var cancelacion = TestContext.Current.CancellationToken;

        var primera = await escenario.Almacen.GuardarAsync(InstitucionA, Imagenes.Png(100, 100), cancelacion);
        var repetida = await escenario.Almacen.GuardarAsync(InstitucionA, Imagenes.Png(100, 100), cancelacion);
        var distinta = await escenario.Almacen.GuardarAsync(InstitucionA, Imagenes.Png(110, 110), cancelacion);
        var deOtra = await escenario.Almacen.GuardarAsync(InstitucionB, Imagenes.Png(100, 100), cancelacion);

        Assert.Equal(primera.Valor.Clave, repetida.Valor.Clave);
        Assert.NotEqual(primera.Valor.Clave, distinta.Valor.Clave);
        Assert.NotEqual(primera.Valor.Clave, deOtra.Valor.Clave);
        Assert.StartsWith($"instituciones/{InstitucionB:D}/", deOtra.Valor.Clave, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>")]
    [InlineData("GIF89a-no-soy-un-logotipo-permitido")]
    [InlineData("")]
    public async Task Un_contenido_que_no_es_PNG_JPEG_ni_WebP_se_rechaza_y_no_se_guarda_nada(string texto)
    {
        await using var escenario = Crear();

        var resultado = await escenario.Almacen.GuardarAsync(InstitucionA, Encoding.UTF8.GetBytes(texto), TestContext.Current.CancellationToken);

        Assert.True(resultado.EsFallo);
        Assert.Equal("logotipo_formato_invalido", resultado.Error!.Codigo);
        Assert.Equal(0, escenario.ObjetosGuardados);
    }

    [Fact]
    public async Task Un_archivo_de_mas_de_1_MB_se_rechaza_y_no_se_guarda_nada()
    {
        await using var escenario = Crear();

        var resultado = await escenario.Almacen.GuardarAsync(
            InstitucionA, Imagenes.Png(100, 100, relleno: 1_048_576), TestContext.Current.CancellationToken);

        Assert.Equal("logotipo_demasiado_grande", resultado.Error!.Codigo);
        Assert.Equal(0, escenario.ObjetosGuardados);
    }

    [Fact]
    public async Task Eliminar_quita_el_objeto_y_eliminar_uno_inexistente_no_falla()
    {
        await using var escenario = Crear();
        var cancelacion = TestContext.Current.CancellationToken;
        var guardado = await escenario.Almacen.GuardarAsync(InstitucionA, Imagenes.Png(100, 100), cancelacion);

        await escenario.Almacen.EliminarAsync(guardado.Valor.Clave, cancelacion);
        await escenario.Almacen.EliminarAsync(guardado.Valor.Clave, cancelacion);

        Assert.Null(await escenario.LeerAsync(guardado.Valor.Clave));
    }

    [Theory]
    [InlineData("")]
    [InlineData("../otra-institucion/logotipo/abc.png")]
    [InlineData("instituciones/no-es-guid/logotipo/abc.png")]
    [InlineData("instituciones/0197a000-0000-7000-8000-00000000000a/otra-carpeta/abc.png")]
    [InlineData("instituciones/0197a000-0000-7000-8000-00000000000a/logotipo/../../x.png")]
    [InlineData("instituciones/0197a000-0000-7000-8000-00000000000a/logotipo/abc.svg")]
    public async Task Una_clave_que_no_es_de_un_logotipo_nunca_se_elimina(string clave)
    {
        await using var escenario = Crear();

        await Assert.ThrowsAsync<ArgumentException>(() => escenario.Almacen.EliminarAsync(clave, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(() => escenario.Almacen.ProgramarEliminacion(clave, TimeSpan.FromHours(24)));
    }

    [Fact]
    public async Task La_limpieza_del_logotipo_anterior_se_programa_con_la_espera_indicada()
    {
        await using var escenario = Crear();
        var guardado = await escenario.Almacen.GuardarAsync(InstitucionA, Imagenes.Png(100, 100), TestContext.Current.CancellationToken);

        escenario.Almacen.ProgramarEliminacion(guardado.Valor.Clave, ClavesDeLogotipo.EsperaDeLaLimpieza);

        Assert.Equal(TimeSpan.FromHours(24), ClavesDeLogotipo.EsperaDeLaLimpieza);
        Assert.Equal([(guardado.Valor.Clave, TimeSpan.FromHours(24))], escenario.EliminacionesProgramadas);
        Assert.NotNull(await escenario.LeerAsync(guardado.Valor.Clave)); // aún no se borra: lo hace el trabajo diferido
    }

    [Fact]
    public async Task La_URL_publica_usa_el_dominio_estatico_de_la_plataforma()
    {
        await using var escenario = Crear();
        var guardado = await escenario.Almacen.GuardarAsync(InstitucionA, Imagenes.Png(100, 100), TestContext.Current.CancellationToken);

        Assert.Equal($"https://static.{Dominio}/{guardado.Valor.Clave}", escenario.Almacen.UrlPublica(guardado.Valor.Clave));
    }
}
