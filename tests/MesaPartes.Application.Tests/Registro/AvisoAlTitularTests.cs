using MesaPartes.Domain.Identidad;

namespace MesaPartes.Application.Tests.Registro;

/// <summary>
/// T150 (FR-049): el aviso al titular de un DNI que alguien intentó registrar se envía como máximo una vez por hora por titular,
/// para que el endpoint no sirva para llenar de correos a una persona.
/// </summary>
public class AvisoAlTitularTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Sin_aviso_previo_corresponde_avisar() => Assert.True(ReglasDeRegistro.DebeAvisarAlTitular(null, Ahora));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(59)]
    public void Con_un_aviso_de_hace_menos_de_una_hora_no_corresponde_avisar(int minutosAtras)
        => Assert.False(ReglasDeRegistro.DebeAvisarAlTitular(Ahora.AddMinutes(-minutosAtras), Ahora));

    [Theory]
    [InlineData(60)]
    [InlineData(61)]
    [InlineData(1440)]
    public void Con_un_aviso_de_hace_una_hora_o_mas_corresponde_avisar(int minutosAtras)
        => Assert.True(ReglasDeRegistro.DebeAvisarAlTitular(Ahora.AddMinutes(-minutosAtras), Ahora));

    [Fact]
    public void La_espera_entre_avisos_es_de_una_hora() => Assert.Equal(TimeSpan.FromHours(1), ReglasDeRegistro.EsperaEntreAvisosAlTitular);
}
