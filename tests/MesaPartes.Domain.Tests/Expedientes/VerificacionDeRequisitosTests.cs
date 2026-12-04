using MesaPartes.Domain.Expedientes;
using static MesaPartes.Domain.Tests.Expedientes.EscenarioDeGestion;

namespace MesaPartes.Domain.Tests.Expedientes;

/// <summary>
/// T279 (FR-266, FR-270; data-model.md <c>verificaciones_requisito.*</c>): una fila por requisito que corresponda según la
/// relación, más <c>relacion_estudiante</c> solo en representaciones. No se admite una lista con filas sin marcar, repetidas o
/// ajenas al trámite congelado.
/// </summary>
public class VerificacionDeRequisitosTests
{
    private static readonly TramiteCongelado Congelado = Tramite();
    private static readonly string Solicitud = Congelado.Requisitos[0].Id.ToString();
    private static readonly string CartaPoder = Congelado.Requisitos[1].Id.ToString();

    [Fact]
    public void Para_si_mismo_corresponde_solo_la_solicitud_sin_carta_poder_ni_relacion()
    {
        Assert.Equal([Solicitud], VerificacionDeRequisitos.ClavesQueCorresponden(Congelado, RelacionConElBeneficiario.Propio));
    }

    [Theory]
    [InlineData(RelacionConElBeneficiario.Padre)]
    [InlineData(RelacionConElBeneficiario.Madre)]
    public void El_padre_o_la_madre_tienen_la_fila_de_relacion_pero_no_la_carta_poder(string relacion)
    {
        Assert.Equal(
            [Solicitud, ClaveDeVerificacion.RelacionEstudiante],
            VerificacionDeRequisitos.ClavesQueCorresponden(Congelado, relacion));
    }

    [Fact]
    public void El_apoderado_tiene_la_carta_poder_y_la_fila_de_relacion_al_final()
    {
        Assert.Equal(
            [Solicitud, CartaPoder, ClaveDeVerificacion.RelacionEstudiante],
            VerificacionDeRequisitos.ClavesQueCorresponden(Congelado, RelacionConElBeneficiario.Apoderado));
    }

    [Fact]
    public void Con_todas_las_filas_conformes_la_verificacion_es_conforme()
    {
        var verificacion = VerificacionDeRequisitos.Crear(Congelado, RelacionConElBeneficiario.Padre,
            [new FilaDeVerificacion(ClaveDeVerificacion.RelacionEstudiante, true), new FilaDeVerificacion(Solicitud, true)]);

        Assert.True(verificacion.EsExito);
        Assert.True(verificacion.Valor.TodasConformes);
        Assert.Empty(verificacion.Valor.NoConformes);
        Assert.Equal([Solicitud, ClaveDeVerificacion.RelacionEstudiante], verificacion.Valor.Filas.Select(f => f.Clave));
    }

    [Fact]
    public void Con_una_fila_no_conforme_la_verificacion_la_informa_y_no_es_conforme()
    {
        var verificacion = VerificacionDeRequisitos.Crear(Congelado, RelacionConElBeneficiario.Padre,
            [new FilaDeVerificacion(Solicitud, true), new FilaDeVerificacion(ClaveDeVerificacion.RelacionEstudiante, false)]);

        Assert.True(verificacion.EsExito);
        Assert.False(verificacion.Valor.TodasConformes);
        Assert.Equal([ClaveDeVerificacion.RelacionEstudiante], verificacion.Valor.NoConformes);
    }

    [Fact]
    public void Si_falta_marcar_una_fila_responde_requisito_faltante_con_cual_falta()
    {
        var verificacion = VerificacionDeRequisitos.Crear(Congelado, RelacionConElBeneficiario.Apoderado,
            [new FilaDeVerificacion(Solicitud, true), new FilaDeVerificacion(ClaveDeVerificacion.RelacionEstudiante, true)]);

        Assert.True(verificacion.EsFallo);
        Assert.Equal("requisito_faltante", verificacion.Error!.Codigo);
        Assert.Contains("Carta poder simple", verificacion.Error.Mensaje, StringComparison.Ordinal);
        Assert.Equal(new[] { CartaPoder }, verificacion.Error.Extensiones!["faltantes"]);
    }

    [Fact]
    public void En_un_tramite_para_si_mismo_no_se_admite_la_fila_de_relacion()
    {
        var verificacion = VerificacionDeRequisitos.Crear(Congelado, RelacionConElBeneficiario.Propio,
            [new FilaDeVerificacion(Solicitud, true), new FilaDeVerificacion(ClaveDeVerificacion.RelacionEstudiante, true)]);

        Assert.True(verificacion.EsFallo);
        Assert.Equal("validacion", verificacion.Error!.Codigo);
    }

    [Fact]
    public void No_se_admite_una_clave_ajena_al_tramite_congelado()
    {
        var verificacion = VerificacionDeRequisitos.Crear(Congelado, RelacionConElBeneficiario.Propio,
            [new FilaDeVerificacion(Solicitud, true), new FilaDeVerificacion(Guid.NewGuid().ToString(), true)]);

        Assert.True(verificacion.EsFallo);
        Assert.Equal("validacion", verificacion.Error!.Codigo);
    }

    [Fact]
    public void No_se_admite_la_misma_fila_dos_veces()
    {
        var verificacion = VerificacionDeRequisitos.Crear(Congelado, RelacionConElBeneficiario.Propio,
            [new FilaDeVerificacion(Solicitud, true), new FilaDeVerificacion(Solicitud, false)]);

        Assert.True(verificacion.EsFallo);
        Assert.Equal("validacion", verificacion.Error!.Codigo);
    }
}
