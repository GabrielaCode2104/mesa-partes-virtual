using System.Text.RegularExpressions;
using MesaPartes.Application.Autenticacion;

namespace MesaPartes.Application.Tests.Autenticacion;

/// <summary>
/// T062 (FR-022, FR-023, P018): TOTP de RFC 6238, rechazo del reuso de un código (ni el mismo ni uno de un paso anterior o
/// igual al último aceptado) y códigos de recuperación propios de 16 caracteres en base32 con un guion. Fallan hasta T063.
/// </summary>
public sealed partial class SegundoFactorTests
{
    // Secreto de los vectores de prueba de RFC 6238 (ASCII "12345678901234567890") en base32.
    private const string ClaveDeLaRfc = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";

    [Theory]
    [InlineData(59, "287082")]
    [InlineData(1111111109, "081804")]
    [InlineData(1111111111, "050471")]
    [InlineData(1234567890, "005924")]
    [InlineData(2000000000, "279037")]
    public void El_codigo_coincide_con_los_vectores_de_prueba_de_la_RFC_6238(long segundos, string esperado)
    {
        var instante = DateTimeOffset.FromUnixTimeSeconds(segundos);

        Assert.Equal(esperado, Totp.Calcular(Base32.Decodificar(ClaveDeLaRfc), Totp.PasoDe(instante)));
    }

    [Fact]
    public void Base32_ida_y_vuelta_y_tolera_minusculas_espacios_y_relleno()
    {
        var bytes = Enumerable.Range(0, 20).Select(i => (byte)(i * 13)).ToArray();

        Assert.Equal(bytes, Base32.Decodificar(Base32.Codificar(bytes)));
        Assert.Equal(Base32.Decodificar("JBSWY3DPEHPK3PXP"), Base32.Decodificar("jbsw y3dp ehpk 3pxp=="));
        Assert.Throws<FormatException>(() => Base32.Decodificar("1890"));
    }

    [Fact]
    public void Un_codigo_correcto_se_acepta_con_la_tolerancia_de_un_paso()
    {
        var ahora = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var paso = Totp.PasoDe(ahora);
        var clave = Base32.Decodificar(ClaveDeLaRfc);

        Assert.Equal(paso, Totp.Validar(ClaveDeLaRfc, Totp.Calcular(clave, paso), ahora, null));
        Assert.Equal(paso - 1, Totp.Validar(ClaveDeLaRfc, Totp.Calcular(clave, paso - 1), ahora, null));
        Assert.Equal(paso + 1, Totp.Validar(ClaveDeLaRfc, Totp.Calcular(clave, paso + 1), ahora, null));
        Assert.Null(Totp.Validar(ClaveDeLaRfc, Totp.Calcular(clave, paso + 3), ahora, null));
    }

    [Fact]
    public void El_mismo_codigo_no_se_acepta_dos_veces_en_la_misma_ventana()
    {
        var ahora = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var codigo = Totp.Calcular(Base32.Decodificar(ClaveDeLaRfc), Totp.PasoDe(ahora));

        var primero = Totp.Validar(ClaveDeLaRfc, codigo, ahora, null);
        var segundo = Totp.Validar(ClaveDeLaRfc, codigo, ahora, primero);

        Assert.NotNull(primero);
        Assert.Null(segundo);
    }

    [Fact]
    public void Un_codigo_de_un_paso_anterior_o_igual_al_ultimo_aceptado_se_rechaza_y_uno_posterior_se_acepta()
    {
        var ahora = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var paso = Totp.PasoDe(ahora);
        var clave = Base32.Decodificar(ClaveDeLaRfc);

        Assert.Null(Totp.Validar(ClaveDeLaRfc, Totp.Calcular(clave, paso - 1), ahora, paso)); // anterior
        Assert.Null(Totp.Validar(ClaveDeLaRfc, Totp.Calcular(clave, paso), ahora, paso)); // igual
        Assert.Equal(paso + 1, Totp.Validar(ClaveDeLaRfc, Totp.Calcular(clave, paso + 1), ahora, paso)); // posterior
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("abcdef")]
    [InlineData("12 456")]
    public void Un_codigo_con_formato_invalido_se_rechaza(string codigo)
    {
        Assert.Null(Totp.Validar(ClaveDeLaRfc, codigo, DateTimeOffset.FromUnixTimeSeconds(1_800_000_000), null));
    }

    // ---------- códigos de recuperación ----------

    [Fact]
    public void Se_generan_10_codigos_distintos_de_16_caracteres_en_base32_con_un_guion_en_medio()
    {
        var codigos = CodigosDeRecuperacion.Generar();

        Assert.Equal(10, codigos.Count);
        Assert.Equal(10, codigos.Distinct().Count());
        Assert.All(codigos, c => Assert.Matches(FormatoDelCodigo(), c));
    }

    [Fact]
    public void Los_codigos_de_dos_generaciones_no_coinciden()
    {
        Assert.Empty(CodigosDeRecuperacion.Generar().Intersect(CodigosDeRecuperacion.Generar()));
    }

    [Theory]
    [InlineData("ABCDEFGH-IJKLMNOP", "ABCDEFGHIJKLMNOP")]
    [InlineData("abcdefgh-ijklmnop", "ABCDEFGHIJKLMNOP")]
    [InlineData(" ABCDEFGH IJKLMNOP ", "ABCDEFGHIJKLMNOP")]
    public void Al_canjear_se_normaliza_mayusculas_guion_y_espacios(string escrito, string esperado)
    {
        Assert.Equal(esperado, CodigosDeRecuperacion.Normalizar(escrito));
    }

    [GeneratedRegex("^[A-Z2-7]{8}-[A-Z2-7]{8}$")]
    private static partial Regex FormatoDelCodigo();
}
