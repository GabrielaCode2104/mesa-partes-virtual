using NetArchTest.Rules;

namespace MesaPartes.Architecture.Tests;

/// <summary>
/// T264, regla de arquitectura 8 (FR-262, R-210): la pasarela simulada y el firmador de webhooks viven en
/// <c>Infrastructure.Pagos.Simulacion</c> y solo los alcanza el registro de pagos, que los usa únicamente en <c>Development</c> y
/// <c>Testing</c>. Ningún tipo de Api ni de Application los referencia. Fallan hasta que T271 los cree.
/// </summary>
public sealed class SimuladorFueraDeProduccionTests
{
    private const string EspacioDelSimulador = "MesaPartes.Infrastructure.Pagos.Simulacion";
    private const string RegistroDePagos = "InfraestructuraDePagos";

    [Fact]
    public void La_pasarela_simulada_y_el_firmador_viven_en_el_espacio_del_simulador()
    {
        var tipos = CapasDeLaSolucion.Cargar(CapasDeLaSolucion.Infrastructure).GetTypes();

        Assert.Contains(tipos, t => t is { Name: "PasarelaSimulada", Namespace: EspacioDelSimulador });
        Assert.Contains(tipos, t => t is { Name: "FirmadorDeWebhooks", Namespace: EspacioDelSimulador });
        Assert.Contains(tipos, t => t is { Name: RegistroDePagos, Namespace: "MesaPartes.Infrastructure.Pagos" });
    }

    [Fact]
    public void Ningun_tipo_de_Api_ni_de_Application_referencia_el_simulador()
    {
        foreach (var capa in new[] { CapasDeLaSolucion.Api, CapasDeLaSolucion.Application })
        {
            var resultado = Types.InAssembly(CapasDeLaSolucion.Cargar(capa))
                .ShouldNot().HaveDependencyOn(EspacioDelSimulador)
                .GetResult();

            Assert.True(resultado.IsSuccessful, $"{capa} referencia el simulador: {string.Join(", ", resultado.FailingTypeNames ?? [])}");
        }
    }

    [Fact]
    public void En_Infrastructure_solo_el_registro_de_pagos_alcanza_el_simulador()
    {
        var resultado = Types.InAssembly(CapasDeLaSolucion.Cargar(CapasDeLaSolucion.Infrastructure))
            .That().DoNotResideInNamespace(EspacioDelSimulador)
            .And().DoNotHaveName(RegistroDePagos)
            .ShouldNot().HaveDependencyOn(EspacioDelSimulador)
            .GetResult();

        Assert.True(resultado.IsSuccessful, $"Tipos que alcanzan el simulador: {string.Join(", ", resultado.FailingTypeNames ?? [])}");
    }
}
