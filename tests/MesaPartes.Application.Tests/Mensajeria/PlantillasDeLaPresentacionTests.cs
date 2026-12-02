using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Presentacion;
using MesaPartes.Infrastructure.Mensajeria;

namespace MesaPartes.Application.Tests.Mensajeria;

/// <summary>
/// T252 (FR-210, FR-258): el aviso de expediente presentado lleva el número, el trámite y la institución, y ningún dato de la
/// persona ni del estudiante.
/// </summary>
public sealed class PlantillasDeLaPresentacionTests
{
    private static readonly Dictionary<string, string> Parametros = new()
    {
        ["numero"] = "2026-000001",
        ["tramite"] = "Constancia de estudios",
        ["institucion"] = "Colegio Los Andes",
    };

    [Theory]
    [InlineData(CanalDeMensaje.Correo)]
    [InlineData(CanalDeMensaje.Sms)]
    public void El_aviso_de_presentacion_lleva_numero_tramite_e_institucion(CanalDeMensaje canal)
    {
        var mensaje = PlantillasDeMensajes.Renderizar(PlantillasDeLaPresentacion.ExpedientePresentado, canal, Parametros);

        Assert.Contains("2026-000001", mensaje.Texto, StringComparison.Ordinal);
        Assert.Contains("Constancia de estudios", mensaje.Texto, StringComparison.Ordinal);
        Assert.Contains("Colegio Los Andes", mensaje.Texto, StringComparison.Ordinal);
    }

    [Fact]
    public void El_aviso_de_presentacion_existe_y_exige_sus_tres_parametros()
    {
        Assert.True(PlantillasDeMensajes.Existe(PlantillasDeLaPresentacion.ExpedientePresentado));
        Assert.Throws<ArgumentException>(() => PlantillasDeMensajes.Validar(
            PlantillasDeLaPresentacion.ExpedientePresentado, new Dictionary<string, string> { ["numero"] = "2026-000001" }));
    }
}
