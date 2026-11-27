using MesaPartes.Infrastructure.Almacenamiento.Falso;

namespace MesaPartes.Application.Tests.Almacenamiento;

/// <summary>T081: el adaptador falso (en memoria) cumple el mismo contrato que el de R2; lo usan las pruebas y el desarrollo local.</summary>
public sealed class AlmacenDeLogotiposFalsoTests : ContratoDeAlmacenDeLogotipos
{
    protected override IEscenarioDeAlmacen Crear() => new EscenarioFalso();

    [Fact]
    public async Task El_adaptador_falso_guarda_en_memoria_y_permite_inspeccionar_lo_guardado()
    {
        var almacen = new AlmacenDeLogotiposFalso(Dominio);
        var guardado = await almacen.GuardarAsync(Guid.CreateVersion7(), Imagenes.Png(100, 100), TestContext.Current.CancellationToken);

        Assert.Single(almacen.Objetos);
        Assert.True(almacen.Objetos.ContainsKey(guardado.Valor.Clave));
    }

    [Fact]
    public async Task Con_URLs_de_desarrollo_la_URL_publica_es_relativa_al_origen_y_pasa_por_el_Worker()
    {
        // El dominio estático no existe en local y la política de contenido solo admite imágenes del propio origen (P060).
        var almacen = new AlmacenDeLogotiposFalso(Dominio, urlsDeDesarrollo: true);
        var guardado = await almacen.GuardarAsync(Guid.CreateVersion7(), Imagenes.Png(100, 100), TestContext.Current.CancellationToken);

        Assert.Equal($"/api/dev/logotipos/{guardado.Valor.Clave}", almacen.UrlPublica(guardado.Valor.Clave));
    }

    [Fact]
    public void Con_URLs_de_desarrollo_una_clave_que_no_es_de_logotipo_se_rechaza()
    {
        var almacen = new AlmacenDeLogotiposFalso(Dominio, urlsDeDesarrollo: true);

        Assert.Throws<ArgumentException>(() => almacen.UrlPublica("../secreto"));
    }

    [Fact]
    public async Task Sin_URLs_de_desarrollo_la_URL_sigue_siendo_la_del_dominio_estatico()
    {
        var almacen = new AlmacenDeLogotiposFalso(Dominio);
        var guardado = await almacen.GuardarAsync(Guid.CreateVersion7(), Imagenes.Png(100, 100), TestContext.Current.CancellationToken);

        Assert.StartsWith($"https://static.{Dominio}/", almacen.UrlPublica(guardado.Valor.Clave), StringComparison.Ordinal);
    }

    private sealed class EscenarioFalso : IEscenarioDeAlmacen
    {
        private readonly AlmacenDeLogotiposFalso _almacen = new(Dominio);

        public Infrastructure.Almacenamiento.Falso.AlmacenDeLogotiposFalso Falso => _almacen;

        public Application.Puertos.IAlmacenDeLogotipos Almacen => _almacen;

        public int ObjetosGuardados => _almacen.Objetos.Count;

        public IReadOnlyList<(string Clave, TimeSpan Espera)> EliminacionesProgramadas => _almacen.EliminacionesProgramadas;

        public Task<ObjetoGuardado?> LeerAsync(string clave)
            => Task.FromResult(_almacen.Objetos.TryGetValue(clave, out var objeto)
                ? new ObjetoGuardado(objeto.Contenido, objeto.TipoDeContenido, objeto.ControlDeCache)
                : null);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
