using MesaPartes.Application.Gestion;

namespace MesaPartes.Application.Tests.Gestion;

/// <summary>
/// T495 (FR-326): las etiquetas se arman en un solo lugar para que las cinco apariciones coincidan. La de firma lleva nombre,
/// cargo, área, fecha y hora de Lima, resultado, huella y código; la del visto bueno nunca lleva «Firmado», huella ni código.
/// </summary>
public sealed class EtiquetasDeFirmaTests
{
    private const string Huella = "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08";

    private static EtiquetaDeFirmaVista Etiqueta(DateTimeOffset firmadoEn, string fechaYHora, string resultado = "aprobado")
        => new("Firmado electrónicamente por Jorge Palomino Ccori, Director, Dirección", "Jorge Palomino Ccori", "Director", "Dirección",
            firmadoEn, fechaYHora, resultado, Huella, "K7M2-9QXA", EtiquetasDeFirma.Leyenda);

    [Fact]
    public void La_etiqueta_completa_lleva_quien_firmo_cuando_el_resultado_la_huella_y_el_codigo()
    {
        var etiqueta = EtiquetasDeFirma.Completa(Etiqueta(new DateTimeOffset(2026, 12, 14, 15, 5, 0, TimeSpan.Zero), "14/12/2026 10:05 a. m."));

        Assert.Equal(
            "Firmado electrónicamente por Jorge Palomino Ccori, Director, Dirección, el 14/12/2026 10:05 a. m., con resultado Aprobado, "
            + $"SHA-256 del original {Huella} y código de verificación K7M2-9QXA.",
            etiqueta);
    }

    [Fact]
    public void Una_denegacion_dice_denegado_y_nunca_hay_dos_puntos_tras_a_m_o_p_m()
    {
        var etiqueta = EtiquetasDeFirma.Completa(
            Etiqueta(new DateTimeOffset(2026, 12, 14, 20, 5, 0, TimeSpan.Zero), "14/12/2026 3:05 p. m.", "denegado"));

        Assert.Contains("el 14/12/2026 3:05 p. m., con resultado Denegado,", etiqueta);
        Assert.DoesNotContain("..", etiqueta);
    }

    [Fact]
    public void La_etiqueta_del_visto_bueno_no_dice_firmado_ni_lleva_huella_ni_codigo()
    {
        var etiqueta = EtiquetasDeFirma.VistoBueno("Rosa Pérez", "Responsable de área", "Secretaría académica");

        Assert.Equal("Visto bueno de Rosa Pérez, Responsable de área, Secretaría académica", etiqueta);
        Assert.DoesNotContain("Firmado", etiqueta, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SHA-256", etiqueta);
        Assert.DoesNotContain("código", etiqueta);
    }
}
