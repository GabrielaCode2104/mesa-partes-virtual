using MesaPartes.Application.Gestion;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Infrastructure.Mensajeria;

namespace MesaPartes.Application.Tests.Mensajeria;

/// <summary>
/// T290 (FR-231, R-08): el aviso de expediente observado lleva solo el número del expediente. El motivo y los requisitos observados
/// no viajan por correo; el solicitante los ve en el seguimiento de su casilla.
/// </summary>
public sealed class PlantillasDeGestionTests
{
    private static readonly Dictionary<string, string> Parametros = new() { ["numero"] = "2026-000007" };

    [Fact]
    public void La_plantilla_de_expediente_observado_existe_y_solo_exige_el_numero()
    {
        Assert.True(PlantillasDeMensajes.Existe(PlantillasDeGestion.ExpedienteObservado));
        PlantillasDeMensajes.Validar(PlantillasDeGestion.ExpedienteObservado, Parametros);
        Assert.Throws<ArgumentException>(() => PlantillasDeMensajes.Validar(PlantillasDeGestion.ExpedienteObservado, new Dictionary<string, string>()));
    }

    [Fact]
    public void El_correo_de_expediente_observado_da_el_numero_y_remite_al_seguimiento_en_la_casilla()
    {
        var mensaje = PlantillasDeMensajes.Renderizar(PlantillasDeGestion.ExpedienteObservado, CanalDeMensaje.Correo, Parametros);

        Assert.Contains("2026-000007", mensaje.Asunto, StringComparison.Ordinal);
        Assert.Contains("2026-000007", mensaje.Texto, StringComparison.Ordinal);
        Assert.Contains("casilla", mensaje.Texto, StringComparison.Ordinal);
        Assert.Contains("plazo", mensaje.Texto, StringComparison.Ordinal);
    }
}
