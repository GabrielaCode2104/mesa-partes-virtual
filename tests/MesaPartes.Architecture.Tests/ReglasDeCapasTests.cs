using NetArchTest.Rules;

namespace MesaPartes.Architecture.Tests;

/// <summary>
/// Reglas de capas del plan (principio VI): Domain sin dependencias; Application solo de Domain;
/// Infrastructure implementa interfaces de Application; Api solo expone endpoints.
/// </summary>
public class ReglasDeCapasTests
{
    private static readonly string[] Paquetes = ["MediatR", "AutoMapper"];

    [Fact]
    public void Domain_no_depende_de_ninguna_otra_capa_ni_de_bibliotecas_de_infraestructura()
    {
        var prohibidos = new[]
        {
            CapasDeLaSolucion.Application, CapasDeLaSolucion.Infrastructure, CapasDeLaSolucion.Api,
            "Microsoft.EntityFrameworkCore", "Npgsql", "Microsoft.AspNetCore",
        };

        var resultado = Types.InAssembly(CapasDeLaSolucion.Cargar(CapasDeLaSolucion.Domain))
            .ShouldNot().HaveDependencyOnAny(prohibidos)
            .GetResult();

        Assert.True(resultado.IsSuccessful, Describir(resultado));
        var referencias = CapasDeLaSolucion.Referencias(CapasDeLaSolucion.Domain);
        Assert.DoesNotContain(referencias, r => prohibidos.Any(p => r.StartsWith(p, StringComparison.Ordinal)));
    }

    [Fact]
    public void Application_solo_depende_de_Domain()
    {
        var prohibidos = new[]
        {
            CapasDeLaSolucion.Infrastructure, CapasDeLaSolucion.Api,
            "Microsoft.EntityFrameworkCore", "Npgsql", "Microsoft.AspNetCore",
        };

        var resultado = Types.InAssembly(CapasDeLaSolucion.Cargar(CapasDeLaSolucion.Application))
            .ShouldNot().HaveDependencyOnAny(prohibidos)
            .GetResult();

        Assert.True(resultado.IsSuccessful, Describir(resultado));
        var referencias = CapasDeLaSolucion.Referencias(CapasDeLaSolucion.Application);
        Assert.DoesNotContain(referencias, r => prohibidos.Any(p => r.StartsWith(p, StringComparison.Ordinal)));
    }

    [Fact]
    public void Infrastructure_no_depende_de_Api()
    {
        var resultado = Types.InAssembly(CapasDeLaSolucion.Cargar(CapasDeLaSolucion.Infrastructure))
            .ShouldNot().HaveDependencyOn(CapasDeLaSolucion.Api)
            .GetResult();

        Assert.True(resultado.IsSuccessful, Describir(resultado));
        Assert.DoesNotContain(CapasDeLaSolucion.Referencias(CapasDeLaSolucion.Infrastructure), r => r == CapasDeLaSolucion.Api);
    }

    [Fact]
    public void Application_no_depende_de_Infrastructure_para_que_Infrastructure_implemente_sus_interfaces()
    {
        // La dirección de la dependencia es Infrastructure -> Application, nunca al revés.
        Assert.DoesNotContain(CapasDeLaSolucion.Referencias(CapasDeLaSolucion.Application), r => r == CapasDeLaSolucion.Infrastructure);
    }

    [Fact]
    public void Api_no_accede_a_datos()
    {
        var prohibidos = new[] { "Microsoft.EntityFrameworkCore", "Npgsql" };

        var resultado = Types.InAssembly(CapasDeLaSolucion.Cargar(CapasDeLaSolucion.Api))
            .ShouldNot().HaveDependencyOnAny(prohibidos)
            .GetResult();

        Assert.True(resultado.IsSuccessful, Describir(resultado));
    }

    [Fact]
    public void Los_controladores_viven_en_el_espacio_de_nombres_de_controladores_y_heredan_de_ControllerBase()
    {
        var ensamblado = CapasDeLaSolucion.Cargar(CapasDeLaSolucion.Api);

        var resultado = Types.InAssembly(ensamblado)
            .That().ResideInNamespace("MesaPartes.Api.Controladores")
            .And().AreClasses()
            .Should().Inherit(typeof(Microsoft.AspNetCore.Mvc.ControllerBase))
            .GetResult();

        Assert.True(resultado.IsSuccessful, Describir(resultado));

        // Ningún controlador fuera de la carpeta de controladores.
        var fuera = Types.InAssembly(ensamblado)
            .That().Inherit(typeof(Microsoft.AspNetCore.Mvc.ControllerBase))
            .Should().ResideInNamespace("MesaPartes.Api.Controladores")
            .GetResult();

        Assert.True(fuera.IsSuccessful, Describir(fuera));
    }

    [Theory]
    [InlineData(CapasDeLaSolucion.Domain)]
    [InlineData(CapasDeLaSolucion.Application)]
    [InlineData(CapasDeLaSolucion.Infrastructure)]
    [InlineData(CapasDeLaSolucion.Api)]
    public void Ninguna_capa_usa_MediatR_ni_AutoMapper(string capa)
    {
        var resultado = Types.InAssembly(CapasDeLaSolucion.Cargar(capa))
            .ShouldNot().HaveDependencyOnAny(Paquetes)
            .GetResult();

        Assert.True(resultado.IsSuccessful, Describir(resultado));
        Assert.DoesNotContain(CapasDeLaSolucion.Referencias(capa), r => Paquetes.Any(p => r.StartsWith(p, StringComparison.Ordinal)));
    }

    private static string Describir(NetArchTest.Rules.TestResult resultado) =>
        resultado.FailingTypeNames is null
            ? string.Empty
            : "Tipos que incumplen la regla: " + string.Join(", ", resultado.FailingTypeNames);
}
