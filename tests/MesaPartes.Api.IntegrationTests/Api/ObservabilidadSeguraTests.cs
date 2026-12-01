using System.Diagnostics;
using MesaPartes.ServiceDefaults;

namespace MesaPartes.Api.IntegrationTests.Api;

/// <summary>T068: la institución se etiqueta solo por identificador y las trazas no conservan cuerpos de solicitudes.</summary>
public sealed class ObservabilidadSeguraTests
{
    private const string NombreDeLaFuente = "MesaPartes.Pruebas.Observabilidad";

    private static readonly ActivitySource Fuente = new(NombreDeLaFuente);

    private static Activity IniciarActividad()
    {
        using var escucha = new ActivityListener
        {
            ShouldListenTo = origen => origen.Name == NombreDeLaFuente,
            Sample = (ref _) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(escucha);
        return Fuente.StartActivity("solicitud")!;
    }

    [Fact]
    public void La_institucion_se_etiqueta_en_la_actividad_actual_solo_con_su_identificador()
    {
        var institucion = Guid.CreateVersion7();
        using var actividad = IniciarActividad();

        AtributosDeObservabilidad.EtiquetarInstitucion(institucion);

        Assert.Equal(institucion.ToString("D"), actividad.GetTagItem(AtributosDeObservabilidad.InstitucionId));
        Assert.Equal("mpv.institucion_id", AtributosDeObservabilidad.InstitucionId);
    }

    [Fact]
    public void Sin_actividad_en_curso_etiquetar_la_institucion_no_falla()
    {
        Activity.Current = null;
        AtributosDeObservabilidad.EtiquetarInstitucion(Guid.CreateVersion7());
    }

    [Theory]
    [InlineData("http.request.body")]
    [InlineData("http.request.body.text")]
    [InlineData("http.response.body")]
    [InlineData("HTTP.REQUEST.BODY")]
    [InlineData("http.request.content")]
    public void El_filtro_quita_los_atributos_con_cuerpos_de_solicitudes_y_respuestas(string clave)
    {
        using var actividad = IniciarActividad();
        actividad.SetTag(clave, "{\"dni\":\"45678912\"}");
        actividad.SetTag("http.request.method", "POST");

        new ProcesadorSinCuerposDeSolicitud().OnEnd(actividad);

        Assert.Null(actividad.GetTagItem(clave));
        Assert.Equal("POST", actividad.GetTagItem("http.request.method"));
        Assert.DoesNotContain(actividad.TagObjects, etiqueta => $"{etiqueta.Value}".Contains("45678912", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("http.request.method", false)]
    [InlineData("http.response.status_code", false)]
    [InlineData("mpv.institucion_id", false)]
    [InlineData("http.request.body.size", true)]
    [InlineData("http.response.body", true)]
    public void Solo_se_consideran_de_cuerpo_los_atributos_con_prefijos_de_cuerpo(string clave, bool esperado)
    {
        Assert.Equal(esperado, ProcesadorSinCuerposDeSolicitud.EsDeCuerpo(clave));
    }
}
