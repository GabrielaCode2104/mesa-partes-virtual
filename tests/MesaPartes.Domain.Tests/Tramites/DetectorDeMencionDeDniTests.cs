using MesaPartes.Domain.Tramites;

namespace MesaPartes.Domain.Tests.Tramites;

/// <summary>
/// T218 (FR-271, D.Leg. 1246): el editor de trámites advierte, sin bloquear, cuando el texto de un requisito o el nombre de su
/// documento mencionan el DNI. Fallan hasta que T225 cree el detector.
/// </summary>
public class DetectorDeMencionDeDniTests
{
    [Fact]
    public void La_advertencia_tiene_el_codigo_requisito_menciona_dni()
    {
        Assert.Equal("requisito_menciona_dni", DetectorDeMencionDeDni.CodigoDeAdvertencia);
    }

    [Theory]
    [InlineData("Copia del DNI del estudiante")]
    [InlineData("copia del dni del padre")]
    [InlineData("DNI")]
    [InlineData("Adjuntar D.N.I. vigente")]
    [InlineData("d.n.i del apoderado")]
    [InlineData("Documento Nacional de Identidad del solicitante")]
    [InlineData("documento nacional de identidad")]
    [InlineData("Fotocopia de su (DNI) por ambos lados")]
    [InlineData("Copia simple del DNI, vigente")]
    [InlineData("Número de DNI:")]
    public void Un_texto_que_menciona_el_dni_devuelve_la_advertencia(string texto)
    {
        Assert.True(DetectorDeMencionDeDni.Menciona(texto), texto);
    }

    [Theory]
    [InlineData("Partida de nacimiento del estudiante")]
    [InlineData("Carta poder simple")]
    [InlineData("Boleta de pago de la tasa")]
    [InlineData("Libreta de notas del año anterior")]
    [InlineData("Declaro que los datos son ciertos.")]
    [InlineData("Constancia de vacante")]
    [InlineData("Documento de identidad del estudiante")] // sin las palabras «nacional» ni la sigla
    [InlineData("Credencial de la asociación de padres")]
    [InlineData("")]
    [InlineData("   ")]
    public void Un_texto_sin_mencion_del_dni_no_devuelve_la_advertencia(string texto)
    {
        Assert.False(DetectorDeMencionDeDni.Menciona(texto), texto);
    }

    [Theory]
    [InlineData("Fundnicio")] // contiene «dni» dentro de una palabra
    [InlineData("Candnidato")]
    [InlineData("Indnicador de grado")]
    public void La_sigla_dentro_de_otra_palabra_no_cuenta(string texto)
    {
        Assert.False(DetectorDeMencionDeDni.Menciona(texto), texto);
    }

    [Fact]
    public void Un_texto_nulo_no_menciona_el_dni()
    {
        Assert.False(DetectorDeMencionDeDni.Menciona(null));
    }

    [Fact]
    public void Se_revisan_el_texto_y_el_nombre_del_documento_de_cada_requisito_y_se_indica_cual()
    {
        var requisitos = new[]
        {
            new NuevoRequisito("Partida de nacimiento", true, ModalidadDeRequisito.Adjuntar, "Partida de nacimiento", CondicionDeRequisito.Siempre),
            new NuevoRequisito("Documento del padre", true, ModalidadDeRequisito.Adjuntar, "Copia del DNI", CondicionDeRequisito.Siempre),
            new NuevoRequisito("Presentar copia de DNI", true, ModalidadDeRequisito.Declarar, null, CondicionDeRequisito.Siempre),
        };

        var advertencias = DetectorDeMencionDeDni.Revisar(requisitos);

        Assert.Equal([2, 3], advertencias.Select(a => a.Posicion));
        Assert.All(advertencias, a => Assert.Equal("requisito_menciona_dni", a.Codigo));
    }

    [Fact]
    public void Sin_menciones_no_hay_advertencias()
    {
        var requisitos = new[] { new NuevoRequisito("Partida", true, ModalidadDeRequisito.Adjuntar, "Partida", CondicionDeRequisito.Siempre) };

        Assert.Empty(DetectorDeMencionDeDni.Revisar(requisitos));
    }
}
