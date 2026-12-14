using MesaPartes.Domain.Legal;
using MesaPartes.Infrastructure.Persistencia.Semillas;

namespace MesaPartes.Application.Tests.Registro;

/// <summary>
/// Enmienda 31 (T479, FR-015, T096): los textos legales de la versión 1 dejan de mencionar el celular como medio de verificación o
/// de aviso (enmienda 30). El único celular que nombran es el «celular de contacto (opcional)» del administrado.
/// </summary>
public sealed class TextosLegalesInicialesTests
{
    [Fact]
    public void Los_terminos_de_notificacion_hablan_solo_de_alertas_al_correo()
    {
        var texto = Texto(TextoLegal.TipoTerminosNotificacion);

        Assert.DoesNotContain("celular", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SMS", texto, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("alertas a mi correo", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void Los_datos_personales_nombran_el_celular_solo_como_celular_de_contacto_opcional()
    {
        var texto = Texto(TextoLegal.TipoDatosPersonales);

        Assert.Contains("celular de contacto (opcional)", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("verific", texto, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Count(texto, "celular"));
    }

    [Fact]
    public void La_declaracion_jurada_no_menciona_el_celular()
    {
        Assert.DoesNotContain("celular", Texto(TextoLegal.TipoDeclaracionJurada), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Cada_texto_sigue_marcado_como_provisional_y_conserva_su_identificador()
    {
        Assert.All(TextosLegalesIniciales.Version1, t => Assert.StartsWith(TextosLegalesIniciales.AvisoProvisional, t.Contenido, StringComparison.Ordinal));
        Assert.Equal(
            ["0197b000-0000-7000-8000-000000000001", "0197b000-0000-7000-8000-000000000002", "0197b000-0000-7000-8000-000000000003"],
            TextosLegalesIniciales.Version1.Select(t => t.Id.ToString()));
    }

    [Fact]
    public void La_actualizacion_de_las_bases_existentes_cambia_contenido_y_huella_de_los_tres_textos_por_identificador()
    {
        var sentencias = TextosLegalesIniciales.SentenciasDeActualizacion();

        Assert.Equal(3, sentencias.Count);
        Assert.All(sentencias, s =>
        {
            Assert.StartsWith("UPDATE textos_legales SET contenido = ", s, StringComparison.Ordinal);
            Assert.Contains("contenido_hash = encode(sha256(convert_to(", s, StringComparison.Ordinal);
            Assert.Contains("WHERE version = 1 AND id = '0197b000-0000-7000-8000-00000000000", s, StringComparison.Ordinal);
        });
    }

    private static string Texto(string tipo) => TextosLegalesIniciales.Version1.Single(t => t.Tipo == tipo).Contenido;
}
