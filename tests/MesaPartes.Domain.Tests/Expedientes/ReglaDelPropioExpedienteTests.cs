using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Domain.Tests.Expedientes;

/// <summary>
/// T279 (FR-240, R-214): nadie del personal actúa sobre un expediente del que es solicitante o beneficiario. La comparación con
/// el beneficiario se hace por índice ciego del DNI, nunca con el DNI en claro.
/// </summary>
public class ReglaDelPropioExpedienteTests
{
    private static readonly Guid Solicitante = Guid.NewGuid();
    private const string DniIdxDelSolicitante = "idx-solicitante";
    private const string DniIdxDelBeneficiario = "idx-beneficiario";

    private static ActorDeGestion Actor(Guid? id = null, string? dniIdx = "idx-otra-persona")
        => new(id ?? Guid.NewGuid(), Roles.MesaDePartes, Guid.NewGuid(), dniIdx);

    [Fact]
    public void La_misma_cuenta_que_presento_es_su_propio_expediente()
    {
        Assert.True(ReglaDelPropioExpediente.EsPropio(Actor(Solicitante), Solicitante, DniIdxDelSolicitante, DniIdxDelBeneficiario));
    }

    [Fact]
    public void Otra_cuenta_con_el_DNI_del_solicitante_es_su_propio_expediente()
    {
        Assert.True(ReglaDelPropioExpediente.EsPropio(
            Actor(dniIdx: DniIdxDelSolicitante), Solicitante, DniIdxDelSolicitante, DniIdxDelBeneficiario));
    }

    [Fact]
    public void Quien_tiene_el_DNI_del_beneficiario_es_su_propio_expediente()
    {
        Assert.True(ReglaDelPropioExpediente.EsPropio(
            Actor(dniIdx: DniIdxDelBeneficiario), Solicitante, DniIdxDelSolicitante, DniIdxDelBeneficiario));
    }

    [Fact]
    public void Otra_persona_con_otro_DNI_puede_actuar()
    {
        Assert.False(ReglaDelPropioExpediente.EsPropio(Actor(), Solicitante, DniIdxDelSolicitante, DniIdxDelBeneficiario));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Un_actor_sin_DNI_registrado_no_coincide_con_un_beneficiario_ni_un_solicitante_sin_DNI(string? dniIdx)
    {
        Assert.False(ReglaDelPropioExpediente.EsPropio(Actor(dniIdx: dniIdx), Solicitante, dniIdx, dniIdx));
    }

    [Fact]
    public void La_comparacion_del_indice_distingue_mayusculas()
    {
        Assert.False(ReglaDelPropioExpediente.EsPropio(
            Actor(dniIdx: DniIdxDelBeneficiario.ToUpperInvariant()), Solicitante, DniIdxDelSolicitante, DniIdxDelBeneficiario));
    }
}
