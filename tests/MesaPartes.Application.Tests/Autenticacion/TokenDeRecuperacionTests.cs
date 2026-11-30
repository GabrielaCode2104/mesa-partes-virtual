using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Compartido;

namespace MesaPartes.Application.Tests.Autenticacion;

/// <summary>T108 (FR-019): el enlace de recuperación vale 30 minutos y su token se arma y se lee sin perder ni aceptar datos de más.</summary>
public sealed class TokenDeRecuperacionTests
{
    private static readonly DateTimeOffset Emision = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Usuario = Guid.Parse("0197a4e0-7c1d-7a35-9d2b-3f6a1c8e5b40");

    [Fact]
    public void La_vigencia_configurada_del_enlace_es_de_30_minutos()
    {
        Assert.Equal(TimeSpan.FromMinutes(30), new SeguridadOptions().VigenciaDelEnlaceDeRecuperacion);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(29, true)]
    [InlineData(30, true)]
    [InlineData(31, false)]
    [InlineData(600, false)]
    public void El_enlace_vale_hasta_30_minutos_despues_de_emitirse(int minutosDespues, bool vigente)
    {
        var vence = Emision + new SeguridadOptions().VigenciaDelEnlaceDeRecuperacion;

        Assert.Equal(vigente, TokenDeRecuperacion.EstaVigente(vence, Emision.AddMinutes(minutosDespues)));
    }

    [Fact]
    public void Un_token_armado_se_lee_con_el_mismo_usuario_vencimiento_y_firma()
    {
        var token = TokenDeRecuperacion.Armar(Usuario, Emision.AddMinutes(30), "firma-de-prueba_-1");

        var partes = TokenDeRecuperacion.Leer(token);

        Assert.NotNull(partes);
        Assert.Equal(Usuario, partes.UsuarioId);
        Assert.Equal(Emision.AddMinutes(30).ToUnixTimeSeconds(), partes.Vence.ToUnixTimeSeconds());
        Assert.Equal("firma-de-prueba_-1", partes.Firma);
    }

    [Fact]
    public void El_token_solo_usa_caracteres_seguros_para_un_fragmento_de_url()
    {
        var token = TokenDeRecuperacion.Armar(Usuario, Emision.AddMinutes(30), "firma-de-prueba_-1");

        Assert.Matches("^[A-Za-z0-9._~-]{16,512}$", token);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("no-es-un-token")]
    [InlineData("AAAA")]
    [InlineData("!!!!.@@@@.####")]
    public void Un_token_ausente_o_con_forma_invalida_no_se_lee(string? token)
    {
        Assert.Null(TokenDeRecuperacion.Leer(token));
    }

    [Fact]
    public void Un_token_truncado_o_duplicado_no_se_lee_o_cambia_la_firma_que_dice()
    {
        var token = TokenDeRecuperacion.Armar(Usuario, Emision.AddMinutes(30), "firma-de-prueba_-1");

        // La estructura puede sobrevivir, pero la firma que se lea ya no es la original y no coincidirá al verificarla.
        foreach (var alterado in new[] { token[..^6], token + token, token[..20] })
        {
            var partes = TokenDeRecuperacion.Leer(alterado);
            Assert.True(partes is null || partes.Firma != "firma-de-prueba_-1");
        }
    }

    [Fact]
    public void El_texto_a_firmar_depende_del_usuario_y_del_vencimiento()
    {
        var base1 = TokenDeRecuperacion.TextoAFirmar(Usuario, Emision);

        Assert.NotEqual(base1, TokenDeRecuperacion.TextoAFirmar(Guid.NewGuid(), Emision));
        Assert.NotEqual(base1, TokenDeRecuperacion.TextoAFirmar(Usuario, Emision.AddSeconds(1)));
        Assert.Equal(base1, TokenDeRecuperacion.TextoAFirmar(Usuario, Emision));
    }
}
