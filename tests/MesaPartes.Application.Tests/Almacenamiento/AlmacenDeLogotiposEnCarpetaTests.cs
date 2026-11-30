using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Almacenamiento.Falso;

namespace MesaPartes.Application.Tests.Almacenamiento;

/// <summary>
/// T155 (P071): en desarrollo el almacén falso guarda también en una carpeta local para que los logotipos sobrevivan a los reinicios
/// del AppHost; sin carpeta sigue siendo solo de memoria (las pruebas) y la producción usa R2.
/// </summary>
public sealed class AlmacenDeLogotiposEnCarpetaTests : IDisposable
{
    private const string Dominio = "mesadepartesvirtual.win";

    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "mpv-logotipos-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, recursive: true);
        }
    }

    [Fact]
    public async Task Un_logotipo_guardado_sobrevive_al_reinicio_porque_un_almacen_nuevo_lo_lee_de_la_carpeta()
    {
        var institucion = Guid.CreateVersion7();
        var original = Imagenes.Png(100, 100);
        var guardado = await new AlmacenDeLogotiposFalso(Dominio, urlsDeDesarrollo: true, _carpeta)
            .GuardarAsync(institucion, original, TestContext.Current.CancellationToken);
        Assert.True(guardado.EsExito);

        var tras = new AlmacenDeLogotiposFalso(Dominio, urlsDeDesarrollo: true, _carpeta);
        var leido = tras.Leer(guardado.Valor.Clave);

        Assert.NotNull(leido);
        Assert.Equal(original, leido.Contenido);
        Assert.Equal("image/png", leido.TipoDeContenido);
        Assert.Equal(ClavesDeLogotipo.ControlDeCache, leido.ControlDeCache);
    }

    [Fact]
    public async Task El_archivo_queda_dentro_de_la_carpeta_con_la_ruta_de_la_clave()
    {
        var guardado = await new AlmacenDeLogotiposFalso(Dominio, carpetaLocal: _carpeta)
            .GuardarAsync(Guid.CreateVersion7(), Imagenes.Png(100, 100), TestContext.Current.CancellationToken);

        var ruta = Path.Combine(_carpeta, guardado.Valor.Clave.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(ruta));
        Assert.StartsWith(Path.GetFullPath(_carpeta), Path.GetFullPath(ruta), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Eliminar_borra_el_archivo_de_la_carpeta()
    {
        var almacen = new AlmacenDeLogotiposFalso(Dominio, carpetaLocal: _carpeta);
        var guardado = await almacen.GuardarAsync(Guid.CreateVersion7(), Imagenes.Png(100, 100), TestContext.Current.CancellationToken);

        await almacen.EliminarAsync(guardado.Valor.Clave, TestContext.Current.CancellationToken);

        Assert.Null(new AlmacenDeLogotiposFalso(Dominio, carpetaLocal: _carpeta).Leer(guardado.Valor.Clave));
    }

    [Fact]
    public async Task Un_logotipo_invalido_no_deja_nada_en_la_carpeta()
    {
        var almacen = new AlmacenDeLogotiposFalso(Dominio, carpetaLocal: _carpeta);

        var guardado = await almacen.GuardarAsync(Guid.CreateVersion7(), new byte[] { 1, 2, 3, 4 }, TestContext.Current.CancellationToken);

        Assert.True(guardado.EsFallo);
        Assert.False(Directory.Exists(_carpeta) && Directory.EnumerateFiles(_carpeta, "*", SearchOption.AllDirectories).Any());
    }

    [Theory]
    [InlineData("../secreto.png")]
    [InlineData("instituciones/../../x.png")]
    [InlineData("C:/Windows/win.ini")]
    public void Una_clave_que_no_es_de_logotipo_no_toca_el_disco(string clave)
        => Assert.Null(new AlmacenDeLogotiposFalso(Dominio, carpetaLocal: _carpeta).Leer(clave));

    [Fact]
    public async Task Sin_carpeta_solo_guarda_en_memoria_y_no_sobrevive()
    {
        var guardado = await new AlmacenDeLogotiposFalso(Dominio).GuardarAsync(Guid.CreateVersion7(), Imagenes.Png(100, 100), TestContext.Current.CancellationToken);

        Assert.Null(new AlmacenDeLogotiposFalso(Dominio).Leer(guardado.Valor.Clave));
        Assert.False(Directory.Exists(_carpeta));
    }
}
