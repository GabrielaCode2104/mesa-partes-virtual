using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Domain.Tests.Tramites;

/// <summary>
/// T486 (enmienda 32, FR-309, FR-313): el modelo del legajo y de la ruta. El adjunto tiene un rol <c>interno</c> para los documentos
/// de las oficinas y la acción de ruta <c>atender</c> pasa a llamarse <c>revisar_visto_bueno</c> («Revisar y dar visto bueno»).
/// </summary>
public sealed class ModeloDelLegajoTests
{
    [Fact]
    public void El_rol_interno_de_un_adjunto_existe_y_es_distinto_de_los_del_administrado_y_del_resultado()
    {
        Assert.Equal("interno", RolDeAdjunto.Interno);
        Assert.DoesNotContain(RolDeAdjunto.Interno, new[] { RolDeAdjunto.Requisito, RolDeAdjunto.Subsanacion, RolDeAdjunto.Respuesta });
    }

    [Theory]
    [InlineData("revisar_requisitos")]
    [InlineData("revisar_visto_bueno")]
    [InlineData("aprobar_firmar")]
    [InlineData("notificar")]
    public void Las_cuatro_acciones_de_un_paso_son_validas(string accion)
        => Assert.True(AccionDePaso.EsValida(accion));

    [Theory]
    [InlineData("atender")]
    [InlineData("Revisar_visto_bueno")]
    [InlineData("")]
    [InlineData(null)]
    public void Otras_acciones_no_son_validas_y_atender_ya_no_existe(string? accion)
        => Assert.False(AccionDePaso.EsValida(accion));

    [Fact]
    public void La_accion_de_visto_bueno_se_llama_revisar_visto_bueno()
        => Assert.Equal("revisar_visto_bueno", AccionDePaso.RevisarVistoBueno);
}
