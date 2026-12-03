using MesaPartes.Domain.Pagos;

namespace MesaPartes.Domain.Tests.Pagos;

/// <summary>
/// T258 (FR-219, FR-222, R-201, R-222): traducción de los estados de Mercado Pago a los cuatro del spec, en el servidor. La tabla
/// vigente es la de la orden (R-222); la de los pagos (R-201) se conserva para leer <c>transactions.payments[]</c>. Un estado
/// desconocido nunca aprueba. Fallan hasta que T268 cree <c>Domain.Pagos</c>.
/// </summary>
public sealed class TraduccionDeEstadosTests
{
    [Theory]
    [InlineData("approved", EstadoDePago.Aprobado, false)]
    [InlineData("pending", EstadoDePago.Pendiente, false)]
    [InlineData("in_process", EstadoDePago.Pendiente, false)]
    [InlineData("authorized", EstadoDePago.Pendiente, false)]
    [InlineData("in_mediation", EstadoDePago.Pendiente, false)]
    [InlineData("rejected", EstadoDePago.Rechazado, false)]
    [InlineData("cancelled", EstadoDePago.Rechazado, false)]
    [InlineData("refunded", EstadoDePago.Reembolsado, false)]
    [InlineData("charged_back", EstadoDePago.Aprobado, true)]
    [InlineData("algo_nuevo", EstadoDePago.Pendiente, true)]
    [InlineData("", EstadoDePago.Pendiente, true)]
    [InlineData(null, EstadoDePago.Pendiente, true)]
    public void Los_estados_de_un_pago_se_traducen_a_los_cuatro_del_spec(string? status, string estado, bool revision)
    {
        var traducido = TraductorDeEstados.DePago(status);

        Assert.Equal(estado, traducido.Estado);
        Assert.Equal(revision, traducido.RequiereRevision);
    }

    [Theory]
    [InlineData("processed", "accredited", EstadoDePago.Aprobado, false)]
    [InlineData("processed", "partially_refunded", EstadoDePago.Aprobado, true)]
    [InlineData("created", "created", EstadoDePago.Pendiente, false)]
    [InlineData("action_required", "waiting_capture", EstadoDePago.Pendiente, false)]
    [InlineData("processing", "in_process", EstadoDePago.Pendiente, false)]
    [InlineData("processing", "pending_review_manual", EstadoDePago.Pendiente, false)]
    [InlineData("failed", "rejected_by_issuer", EstadoDePago.Rechazado, false)]
    [InlineData("failed", "insufficient_amount", EstadoDePago.Rechazado, false)]
    [InlineData("failed", null, EstadoDePago.Rechazado, false)]
    [InlineData("canceled", "canceled", EstadoDePago.Rechazado, false)]
    [InlineData("expired", "expired", EstadoDePago.Pendiente, true)]
    [InlineData("refunded", "refunded", EstadoDePago.Reembolsado, false)]
    [InlineData("estado_nuevo", "x", EstadoDePago.Pendiente, true)]
    [InlineData(null, null, EstadoDePago.Pendiente, true)]
    public void Los_estados_de_una_orden_se_traducen_segun_r222(string? status, string? detalle, string estado, bool revision)
    {
        var traducido = TraductorDeEstados.DeOrden(status, detalle);

        Assert.Equal(estado, traducido.Estado);
        Assert.Equal(revision, traducido.RequiereRevision);
    }

    [Theory]
    [InlineData("processed", "otro_detalle")]
    [InlineData("processed", null)]
    [InlineData("PROCESSED", "ACCREDITED")]
    public void Una_orden_procesada_solo_se_aprueba_con_el_detalle_acreditado_exacto(string status, string? detalle)
    {
        var traducido = TraductorDeEstados.DeOrden(status, detalle);

        Assert.NotEqual(EstadoDePago.Aprobado, traducido.Estado);
        Assert.True(traducido.RequiereRevision);
    }

    [Fact]
    public void El_motivo_de_un_rechazo_se_explica_en_lenguaje_simple()
    {
        Assert.Equal("La tarjeta no tiene fondos suficientes.", TraductorDeEstados.MotivoDeRechazo("insufficient_amount"));
        Assert.Equal("El banco emisor rechazó el pago.", TraductorDeEstados.MotivoDeRechazo("rejected_by_issuer"));
        Assert.Equal("El pago fue cancelado o venció sin completarse.", TraductorDeEstados.MotivoDeRechazo("canceled"));
        Assert.Equal("El pago no se pudo completar.", TraductorDeEstados.MotivoDeRechazo("detalle_que_no_conocemos"));
        Assert.Equal("El pago no se pudo completar.", TraductorDeEstados.MotivoDeRechazo(null));
    }
}
