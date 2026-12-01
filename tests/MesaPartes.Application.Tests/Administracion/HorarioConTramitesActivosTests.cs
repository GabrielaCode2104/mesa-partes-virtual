using MesaPartes.Application.Administracion;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Tests.Administracion;

/// <summary>T226 (FR-264, R-215): el error del horario sin tramos con trámites activos y el puerto por defecto del módulo 1.</summary>
public sealed class HorarioConTramitesActivosTests
{
    [Fact]
    public void El_error_es_un_conflicto_con_el_codigo_del_contrato_y_un_mensaje_que_dice_que_hacer()
    {
        var error = HorarioConTramitesActivos.Error;

        Assert.Equal("horario_con_tramites_activos", error.Codigo);
        Assert.Equal(TipoDeError.Conflicto, error.Tipo);
        Assert.Contains("Desactive", error.Mensaje, StringComparison.Ordinal);
        Assert.Null(error.Extensiones);
    }

    [Fact]
    public void El_error_con_la_lista_trae_el_total_y_a_lo_sumo_20_tramites()
    {
        var primeros = Enumerable.Range(1, 25).Select(i => new TramiteActivoResumen(Guid.NewGuid(), $"Trámite {i}")).ToList();

        var error = HorarioConTramitesActivos.Con(new TramitesActivos(30, primeros));

        Assert.Equal(30, error.Extensiones!["totalTramitesActivos"]);
        Assert.Equal(20, ((System.Collections.IEnumerable)error.Extensiones["tramitesActivos"]).Cast<object>().Count());
        Assert.Equal("horario_con_tramites_activos", error.Codigo);
    }

    [Fact]
    public async Task Sin_el_modulo_2_el_puerto_por_defecto_no_encuentra_trámites_activos()
    {
        var activos = await new SinTramitesActivos().ConsultarAsync(20, TestContext.Current.CancellationToken);

        Assert.Equal(0, activos.Total);
        Assert.Empty(activos.Primeros);
    }
}
