using MesaPartes.Api.Configuracion;
using MesaPartes.Api.IntegrationTests.Soporte;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MesaPartes.Api.IntegrationTests.Registros;

/// <summary>
/// T358 (RNF-28): el nivel mínimo de <c>Microsoft.AspNetCore.Mvc*</c> queda en <c>Information</c> sin importar las reglas de la
/// configuración ni las del código (generales, propias del proveedor, con comodín o con función de filtro); las demás
/// categorías siguen bajando a <c>Trace</c>. No necesita base de datos.
/// </summary>
public sealed class NivelDeRegistrosDeMvcTests
{
    private const string Invocador = "Microsoft.AspNetCore.Mvc.Infrastructure.ControllerActionInvoker";

    public static TheoryData<string, string> ReglasDeConfiguracion => new()
    {
        { "Logging:LogLevel:Default", "Trace" },
        { "Logging:LogLevel:Microsoft.AspNetCore", "Trace" },
        { "Logging:LogLevel:Microsoft.AspNetCore.Mvc", "Trace" },
        { $"Logging:LogLevel:{Invocador}", "Debug" },
        { "Logging:LogLevel:Microsoft.AspNetCore.Mvc*", "Trace" },
        { "Logging:LogLevel:*.ControllerActionInvoker", "Trace" },
        { $"Logging:{typeof(RegistrosCapturados).FullName}:LogLevel:Default", "Trace" },
        { $"Logging:{typeof(RegistrosCapturados).FullName}:LogLevel:{Invocador}", "Trace" },
    };

    [Theory]
    [MemberData(nameof(ReglasDeConfiguracion))]
    public void Ninguna_regla_de_la_configuracion_baja_mvc_por_debajo_de_information(string clave, string nivel)
    {
        using var proveedor = Construir(registro => registro.AddConfiguration(
            new ConfigurationBuilder().AddInMemoryCollection([new(clave, nivel)]).Build().GetSection("Logging")));
        var fabrica = proveedor.GetRequiredService<ILoggerFactory>();

        var mvc = fabrica.CreateLogger(Invocador);
        Assert.False(mvc.IsEnabled(LogLevel.Trace));
        Assert.False(mvc.IsEnabled(LogLevel.Debug));
        Assert.True(mvc.IsEnabled(LogLevel.Information));
    }

    [Fact]
    public void Las_reglas_del_codigo_tampoco_lo_bajan_y_las_demas_categorias_siguen_en_trace()
    {
        using var proveedor = Construir(registro => registro
            .SetMinimumLevel(LogLevel.Trace)
            .AddFilter<RegistrosCapturados>(null, LogLevel.Trace)
            .AddFilter<RegistrosCapturados>("Microsoft.AspNetCore.Mvc.Infrastructure", LogLevel.Trace)
            .AddFilter((_, _, _) => true));
        var fabrica = proveedor.GetRequiredService<ILoggerFactory>();

        Assert.False(fabrica.CreateLogger(Invocador).IsEnabled(LogLevel.Debug));
        Assert.False(fabrica.CreateLogger("Microsoft.AspNetCore.Mvc.ModelBinding.ParameterBinder").IsEnabled(LogLevel.Trace));
        Assert.True(fabrica.CreateLogger(Invocador).IsEnabled(LogLevel.Information));
        Assert.True(fabrica.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command").IsEnabled(LogLevel.Trace));
        Assert.True(fabrica.CreateLogger("Microsoft.AspNetCore.Routing.EndpointMiddleware").IsEnabled(LogLevel.Trace));
    }

    [Fact]
    public void Una_regla_mas_alta_que_information_se_respeta()
    {
        using var proveedor = Construir(registro => registro.AddFilter("Microsoft.AspNetCore.Mvc", LogLevel.Warning));

        var mvc = proveedor.GetRequiredService<ILoggerFactory>().CreateLogger(Invocador);
        Assert.False(mvc.IsEnabled(LogLevel.Information));
        Assert.True(mvc.IsEnabled(LogLevel.Warning));
    }

    /// <summary>Registro con el proveedor de captura, las reglas de la prueba y, al final, el nivel fijado de MVC.</summary>
    private static ServiceProvider Construir(Action<ILoggingBuilder> reglas)
    {
        var servicios = new ServiceCollection();
        servicios.AddLogging(registro =>
        {
            registro.AddProvider(new RegistrosCapturados());
            reglas(registro);
            registro.FijarNivelMinimoDeMvc();
        });
        return servicios.BuildServiceProvider();
    }
}
