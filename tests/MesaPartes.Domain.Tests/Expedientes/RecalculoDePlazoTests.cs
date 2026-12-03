using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Domain.Tests.Expedientes;

/// <summary>
/// T361 (enmienda 9, FR-276): el expediente recalcula su vencimiento con la regla vigente desde el inicio del plazo guardado. Un
/// plazo guardado con un cálculo anterior se simula presentando con un calendario y recalculando con otro que tiene un día
/// inhábil más dentro del plazo.
/// </summary>
public class RecalculoDePlazoTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid Area = Guid.NewGuid();

    // Martes 01/09/2026 a las 10:00 en Lima; septiembre de 2026 no tiene feriados nacionales.
    private static readonly DateTimeOffset Presentado = new(2026, 9, 1, 15, 0, 0, TimeSpan.Zero);

    private static readonly HorarioDeAtencion Horario = HorarioDeAtencion.Crear(
        [.. Enumerable.Range(1, 5).Select(d => new TramoDeAtencion(d, new TimeOnly(8, 0), new TimeOnly(17, 0)))]).Valor;

    private static Expediente Presentar(decimal costo)
    {
        var tramite = Tramite.Crear(Institucion, "Constancia de estudios", "Constancia.", Dinero.Crear(costo).Valor, 3, Area,
            [new NuevoRequisito("Solicitud", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre)],
            [new NuevoPaso(Area, AccionDePaso.RevisarRequisitos)]).Valor;
        return Expediente.Presentar(Institucion, NumeroDeExpediente.Crear(2026, 1), TramiteCongelado.Desde(tramite), Guid.NewGuid(),
            Guid.NewGuid(), Presentado, Horario, new HashSet<DateOnly>()).Valor.Expediente;
    }

    [Fact]
    public void Con_un_dia_inhabil_nuevo_dentro_del_plazo_el_vencimiento_se_corre_y_devuelve_el_anterior_y_el_nuevo()
    {
        var expediente = Presentar(0m);
        var anterior = expediente.VenceEn!.Value;
        var version = expediente.Version;

        var recalculado = expediente.RecalcularPlazo(Horario, new HashSet<DateOnly> { new(2026, 9, 3) });

        Assert.True(recalculado.EsExito);
        Assert.NotNull(recalculado.Valor);
        Assert.Equal(anterior, recalculado.Valor.Anterior);
        Assert.Equal(new DateTimeOffset(2026, 9, 7, 22, 0, 0, TimeSpan.Zero), recalculado.Valor.Nuevo); // 2, 4 y 7 a las 17:00
        Assert.Equal(recalculado.Valor.Nuevo, expediente.VenceEn);
        Assert.Equal(new DateTimeOffset(2026, 9, 7, 5, 0, 0, TimeSpan.Zero), expediente.PorVencerDesde);
        Assert.Equal(version + 1, expediente.Version);
    }

    [Fact]
    public void Con_el_mismo_calendario_no_cambia_nada()
    {
        var expediente = Presentar(0m);
        var vence = expediente.VenceEn;
        var version = expediente.Version;

        var recalculado = expediente.RecalcularPlazo(Horario, new HashSet<DateOnly>());

        Assert.True(recalculado.EsExito);
        Assert.Null(recalculado.Valor);
        Assert.Equal(vence, expediente.VenceEn);
        Assert.Equal(version, expediente.Version);
    }

    [Fact]
    public void Un_expediente_pendiente_de_pago_no_tiene_plazo_que_recalcular()
    {
        var expediente = Presentar(30m);

        var recalculado = expediente.RecalcularPlazo(Horario, new HashSet<DateOnly> { new(2026, 9, 3) });

        Assert.True(recalculado.EsExito);
        Assert.Null(recalculado.Valor);
        Assert.Null(expediente.VenceEn);
    }

    [Fact]
    public void Sin_horario_devuelve_el_error_de_la_calculadora_sin_cambiar_el_vencimiento()
    {
        var expediente = Presentar(0m);
        var vence = expediente.VenceEn;

        var recalculado = expediente.RecalcularPlazo(HorarioDeAtencion.Crear([]).Valor, new HashSet<DateOnly>());

        Assert.True(recalculado.EsFallo);
        Assert.Equal("sin_horario_de_atencion", recalculado.Error!.Codigo);
        Assert.Equal(vence, expediente.VenceEn);
    }
}
