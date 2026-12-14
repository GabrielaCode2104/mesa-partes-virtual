using MesaPartes.Application.Gestion;
using MesaPartes.Domain.Expedientes;

namespace MesaPartes.Application.Tests.Gestion;

/// <summary>
/// T492 (enmienda 32, FR-314, FR-230, FR-233): la hoja de ruta dice de dónde viene de verdad cada derivación sin modificar los
/// movimientos guardados, y la ruta marca «Completado» lo que ya se hizo y «En curso» solo lo que está en marcha.
/// </summary>
public sealed class HojaDeRutaDeGestionTests
{
    private static readonly Guid Mesa = Guid.NewGuid();
    private static readonly Guid Secretaria = Guid.NewGuid();
    private static readonly Guid Direccion = Guid.NewGuid();

    private static Movimiento Derivado(int secuencia, Guid? origen, Guid? destino) => new()
    {
        Id = Guid.NewGuid(),
        Secuencia = secuencia,
        Accion = AccionDeMovimiento.Derivado,
        AreaOrigenId = origen,
        AreaDestinoId = destino,
    };

    [Fact]
    public void Una_derivacion_con_origen_distinto_del_destino_conserva_su_origen()
    {
        var hoja = new[] { Derivado(2, Mesa, Secretaria) };

        Assert.Equal([Mesa], HojaDeRutaDeGestion.OrigenesReales(hoja, Mesa));
    }

    [Fact]
    public void Un_movimiento_antiguo_con_origen_igual_al_destino_toma_el_destino_del_movimiento_anterior()
    {
        var hoja = new[] { Derivado(2, Mesa, Secretaria), Derivado(4, Direccion, Direccion) };

        var origenes = HojaDeRutaDeGestion.OrigenesReales(hoja, Mesa);

        Assert.Equal([Mesa, Secretaria], origenes);
        Assert.Equal(Direccion, hoja[1].AreaOrigenId); // los movimientos guardados no se modifican (FR-230)
    }

    [Fact]
    public void La_primera_derivacion_con_origen_igual_al_destino_toma_el_area_del_primer_paso_de_la_ruta()
    {
        var hoja = new[] { Derivado(2, Secretaria, Secretaria) };

        Assert.Equal([Mesa], HojaDeRutaDeGestion.OrigenesReales(hoja, Mesa));
    }

    [Fact]
    public void Un_movimiento_sin_areas_queda_sin_origen_y_no_rompe_la_cadena()
    {
        var verificado = new Movimiento { Id = Guid.NewGuid(), Secuencia = 1, Accion = AccionDeMovimiento.Verificado };
        var hoja = new[] { verificado, Derivado(2, Secretaria, Secretaria) };

        Assert.Equal([null, Mesa], HojaDeRutaDeGestion.OrigenesReales(hoja, Mesa));
    }

    [Theory]
    [InlineData(1, 3, EstadoDeExpediente.EnAtencion, "hecho")]
    [InlineData(3, 3, EstadoDeExpediente.EnAtencion, "actual")]
    [InlineData(4, 3, EstadoDeExpediente.EnAtencion, "pendiente")]
    [InlineData(3, 3, EstadoDeExpediente.ParaAprobacion, "actual")]
    public void Mientras_se_atiende_solo_el_paso_actual_esta_en_curso(int orden, int pasoActual, string estado, string esperado)
        => Assert.Equal(esperado, HojaDeRutaDeGestion.EstadoDelPaso(orden, pasoActual, estado));

    [Theory]
    [InlineData(EstadoDeExpediente.Resuelto)]
    [InlineData(EstadoDeExpediente.Notificado)]
    [InlineData(EstadoDeExpediente.Archivado)]
    public void Tras_resolver_o_notificar_el_paso_resuelto_esta_completado_y_ninguno_queda_en_curso(string estado)
    {
        var estados = Enumerable.Range(1, 4).Select(orden => HojaDeRutaDeGestion.EstadoDelPaso(orden, 3, estado)).ToList();

        Assert.Equal(["hecho", "hecho", "hecho", "pendiente"], estados);
        Assert.DoesNotContain("actual", estados);
    }
}
