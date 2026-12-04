using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Api.IntegrationTests.Aislamiento;

/// <summary>
/// T029: los filtros globales de EF Core y RLS como dos capas independientes sobre las entidades reales. Se escribieron
/// antes de la migración; T038 retiró su Skip y ahora pasan.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class FiltrosDeEfTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private readonly string _nombreBase = "t029f_" + Guid.NewGuid().ToString("N");
    private readonly Guid _institucionA = Guid.NewGuid();
    private readonly Guid _institucionB = Guid.NewGuid();

    public async ValueTask InitializeAsync()
    {
        await EsquemaInicial.PrepararAsync(postgres, _nombreBase, TestContext.Current.CancellationToken);
        await EsquemaInicial.SembrarInvitacionAsync(postgres, _nombreBase, _institucionA, TestContext.Current.CancellationToken);
        await EsquemaInicial.SembrarInvitacionAsync(postgres, _nombreBase, _institucionB, TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync() => await postgres.EliminarBaseAsync(_nombreBase);

    [Fact]
    public async Task IgnoreQueryFilters_devuelve_cero_filas_de_otra_institucion_porque_RLS_las_oculta()
    {
        using var contexto = AbrirComoAplicacion(_institucionB);
        var tipos = TiposPorInstitucion(contexto);
        Assert.NotEmpty(tipos); // la regla no puede pasar de forma vacía

        foreach (var tipo in tipos)
        {
            // Sin el filtro de EF Core solo quedan visibles las filas de la institución de la variable de sesión.
            var sinFiltros = await ContarSinFiltrosAsync(contexto, tipo);
            var filasDeA = await ContarDeAsync(contexto, tipo, _institucionA);
            var filasDeB = await ContarDeAsync(contexto, tipo, _institucionB);

            Assert.Equal(0, filasDeA);
            Assert.Equal(filasDeB, sinFiltros);
        }
    }

    [Fact]
    public async Task Sin_institucion_fijada_ninguna_entidad_por_institucion_se_consulta()
    {
        using var contexto = AbrirComoAplicacion(institucion: null);

        foreach (var tipo in TiposPorInstitucion(contexto))
        {
            var excepcion = await Record.ExceptionAsync(() => ContarFiltradasAsync(contexto, tipo));

            Assert.NotNull(excepcion);
            Assert.True(
                excepcion is InvalidOperationException,
                $"{tipo.Name}: se esperaba InvalidOperationException (falla cerrado) y fue {excepcion.GetType().FullName}: {excepcion.Message}");
        }
    }

    // ---------- Apoyo ----------

    private MesaPartesDbContext AbrirComoAplicacion(Guid? institucion)
    {
        var contexto = new ContextoDeInstitucion();
        if (institucion is not null)
        {
            contexto.FijarInstitucion(institucion.Value);
        }

        var opciones = new DbContextOptionsBuilder<MesaPartesDbContext>()
            .UseNpgsql(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Aplicacion))
            .AddInterceptors(new InterceptorDeConexion())
            .Options;
        return new MesaPartesDbContext(opciones, contexto, new RelojSimulado());
    }

    private static List<Type> TiposPorInstitucion(MesaPartesDbContext contexto)
        => contexto.Model.GetEntityTypes()
            .Where(t => typeof(IPerteneceAInstitucion).IsAssignableFrom(t.ClrType))
            .Select(t => t.ClrType)
            .ToList();

    private static Task<int> ContarSinFiltrosAsync(MesaPartesDbContext contexto, Type tipo)
        => Invocar(nameof(ContarSinFiltros), tipo, contexto, Guid.Empty);

    private static Task<int> ContarFiltradasAsync(MesaPartesDbContext contexto, Type tipo)
        => Invocar(nameof(ContarFiltradas), tipo, contexto, Guid.Empty);

    private static Task<int> ContarDeAsync(MesaPartesDbContext contexto, Type tipo, Guid institucion)
        => Invocar(nameof(ContarDe), tipo, contexto, institucion);

    private static Task<int> Invocar(string metodo, Type tipo, MesaPartesDbContext contexto, Guid institucion)
    {
        var generico = typeof(FiltrosDeEfTests)
            .GetMethod(metodo, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .MakeGenericMethod(tipo);
        try
        {
            return (Task<int>)generico.Invoke(null, [contexto, institucion])!;
        }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null)
        {
            // Si el método falla de forma síncrona, la reflexión envuelve la excepción real; se devuelve como tarea fallida.
            return Task.FromException<int>(ex.InnerException);
        }
    }

    private static Task<int> ContarSinFiltros<T>(MesaPartesDbContext contexto, Guid _)
        where T : class
        => contexto.Set<T>().IgnoreQueryFilters().CountAsync(TestContext.Current.CancellationToken);

    private static Task<int> ContarFiltradas<T>(MesaPartesDbContext contexto, Guid _)
        where T : class
        => contexto.Set<T>().CountAsync(TestContext.Current.CancellationToken);

    private static Task<int> ContarDe<T>(MesaPartesDbContext contexto, Guid institucion)
        where T : class
        => contexto.Set<T>().IgnoreQueryFilters()
            .Where(e => ((IPerteneceAInstitucion)e).InstitucionId == institucion)
            .CountAsync(TestContext.Current.CancellationToken);
}
