using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Tramites;
using static MesaPartes.Domain.Tests.Expedientes.EscenarioDeGestion;

namespace MesaPartes.Domain.Tests.Expedientes;

/// <summary>
/// T492 (enmienda 32, FR-314): la derivación escribe el origen real, el área de quien deriva, y no el área que el trámite tenía al
/// presentarse, que podía ser la misma de destino y mostraba «De Secretaría a Secretaría».
/// </summary>
public sealed class OrigenDeLaDerivacionTests
{
    [Fact]
    public void Mesa_de_partes_deriva_desde_su_area_aunque_el_tramite_pertenezca_al_area_de_destino()
    {
        // El trámite pertenece a Secretaría: el expediente se presenta con Secretaría como área actual, pero lo revisa mesa de partes.
        var tramite = TramiteCongelado.Desde(Domain.Tramites.Tramite.Crear(
            Institucion, "Constancia de estudios", "Constancia.", Dinero.Crear(0m).Valor, 10, Secretaria,
            [new NuevoRequisito("Solicitud dirigida al director", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre)],
            [new NuevoPaso(MesaDePartes, AccionDePaso.RevisarRequisitos), new NuevoPaso(Secretaria, AccionDePaso.RevisarVistoBueno)]).Valor);
        var expediente = Presentar(tramite);
        var verificacion = VerificacionDeRequisitos.Crear(
            expediente.TramiteCongelado, RelacionConElBeneficiario.Propio, [new FilaDeVerificacion(Clave(expediente, 0), true)]).Valor;

        var cambio = expediente.VerificarYDerivar(Mesa(), verificacion, null, null, null, null, 2, Lima(2, 9)).Valor;

        var derivado = Assert.Single(cambio.Movimientos, m => m.Accion == AccionDeMovimiento.Derivado);
        Assert.Equal(MesaDePartes, derivado.AreaOrigenId);
        Assert.Equal(Secretaria, derivado.AreaDestinoId);
    }
}
