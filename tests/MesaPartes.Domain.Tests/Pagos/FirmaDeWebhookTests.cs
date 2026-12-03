using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MesaPartes.Domain.Pagos;

namespace MesaPartes.Domain.Tests.Pagos;

/// <summary>
/// T258 (FR-219, R-202, R-222): validación del encabezado <c>x-signature</c> de Mercado Pago. La plantilla
/// <c>id:{data.id};request-id:{x-request-id};ts:{ts};</c> con HMAC-SHA256 es la suposición documentada en R-222 (se confirma en
/// el sandbox con T276). Fallan hasta que T268 cree <c>Domain.Pagos</c>.
/// </summary>
public sealed class FirmaDeWebhookTests
{
    private const string Secreto = "secreto-de-prueba-de-la-institucion";
    private const string RequestId = "bb56a2f1-6aae-46ac-982e-9dcd3581d08e";
    private const string OrdenId = "ORD01JQ4S4KY8HWQ6NA5PXB65B3D3";
    private static readonly DateTimeOffset Ahora = new(2026, 12, 3, 15, 0, 0, TimeSpan.Zero);

    private static string Segundos(DateTimeOffset instante) => instante.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    /// <summary>Firma calculada aparte de la clase que se prueba, para no validar el código con el mismo código.</summary>
    private static string FirmaEsperada(string manifiesto, string secreto = Secreto)
        => Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secreto), Encoding.UTF8.GetBytes(manifiesto)));

    private static string Encabezado(string ts, string v1) => $"ts={ts},v1={v1}";

    [Fact]
    public void El_manifiesto_sigue_la_plantilla_con_el_id_en_minusculas()
    {
        Assert.Equal(
            $"id:{OrdenId.ToLowerInvariant()};request-id:{RequestId};ts:1764774000;",
            FirmaDeWebhook.Manifiesto(OrdenId, RequestId, "1764774000"));
    }

    [Fact]
    public void El_manifiesto_omite_el_request_id_cuando_no_llega()
    {
        Assert.Equal("id:123;ts:1764774000;", FirmaDeWebhook.Manifiesto("123", null, "1764774000"));
    }

    [Fact]
    public void El_manifiesto_omite_el_id_cuando_no_llega()
    {
        Assert.Equal($"request-id:{RequestId};ts:1764774000;", FirmaDeWebhook.Manifiesto(null, RequestId, "1764774000"));
    }

    [Fact]
    public void Calcular_produce_hmac_sha256_en_hexadecimal_en_minusculas()
    {
        var manifiesto = FirmaDeWebhook.Manifiesto(OrdenId, RequestId, Segundos(Ahora));

        Assert.Equal(FirmaEsperada(manifiesto), FirmaDeWebhook.Calcular(Secreto, manifiesto));
    }

    [Fact]
    public void Una_firma_correcta_con_request_id_es_valida()
    {
        var ts = Segundos(Ahora);
        var firma = FirmaEsperada($"id:{OrdenId.ToLowerInvariant()};request-id:{RequestId};ts:{ts};");

        var resultado = FirmaDeWebhook.Validar(Encabezado(ts, firma), RequestId, OrdenId, Secreto, Ahora);

        Assert.True(resultado.EsValida);
        Assert.Equal(MotivoDeRechazoDeFirma.Ninguno, resultado.Motivo);
    }

    [Fact]
    public void Una_firma_correcta_sin_request_id_es_valida()
    {
        var ts = Segundos(Ahora);
        var firma = FirmaEsperada($"id:{OrdenId.ToLowerInvariant()};ts:{ts};");

        Assert.True(FirmaDeWebhook.Validar(Encabezado(ts, firma), null, OrdenId, Secreto, Ahora).EsValida);
    }

    [Fact]
    public void El_id_alfanumerico_se_firma_en_minusculas_aunque_llegue_en_mayusculas()
    {
        var ts = Segundos(Ahora);
        var firmaConMayusculas = FirmaEsperada($"id:{OrdenId};request-id:{RequestId};ts:{ts};");

        var resultado = FirmaDeWebhook.Validar(Encabezado(ts, firmaConMayusculas), RequestId, OrdenId, Secreto, Ahora);

        Assert.False(resultado.EsValida);
        Assert.Equal(MotivoDeRechazoDeFirma.NoCoincide, resultado.Motivo);
    }

    [Fact]
    public void Se_aceptan_las_partes_del_encabezado_en_otro_orden_y_con_espacios()
    {
        var ts = Segundos(Ahora);
        var firma = FirmaEsperada($"id:{OrdenId.ToLowerInvariant()};request-id:{RequestId};ts:{ts};");

        Assert.True(FirmaDeWebhook.Validar($"v1={firma}, ts={ts}", RequestId, OrdenId, Secreto, Ahora).EsValida);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Sin_encabezado_se_rechaza(string? encabezado)
    {
        var resultado = FirmaDeWebhook.Validar(encabezado, RequestId, OrdenId, Secreto, Ahora);

        Assert.False(resultado.EsValida);
        Assert.Equal(MotivoDeRechazoDeFirma.FaltaEncabezado, resultado.Motivo);
    }

    [Theory]
    [InlineData("v1=abcdef")]
    [InlineData("ts=1764774000")]
    [InlineData("ts=no-es-numero,v1=abcdef")]
    [InlineData("basura")]
    [InlineData("ts=,v1=")]
    public void Un_encabezado_mal_formado_se_rechaza(string encabezado)
    {
        var resultado = FirmaDeWebhook.Validar(encabezado, RequestId, OrdenId, Secreto, Ahora);

        Assert.False(resultado.EsValida);
        Assert.Equal(MotivoDeRechazoDeFirma.FormatoInvalido, resultado.Motivo);
    }

    [Fact]
    public void Una_firma_con_otro_secreto_se_rechaza()
    {
        var ts = Segundos(Ahora);
        var firma = FirmaEsperada($"id:{OrdenId.ToLowerInvariant()};request-id:{RequestId};ts:{ts};", "secreto-de-otra-institucion");

        var resultado = FirmaDeWebhook.Validar(Encabezado(ts, firma), RequestId, OrdenId, Secreto, Ahora);

        Assert.False(resultado.EsValida);
        Assert.Equal(MotivoDeRechazoDeFirma.NoCoincide, resultado.Motivo);
    }

    [Fact]
    public void Una_firma_de_otra_orden_se_rechaza()
    {
        var ts = Segundos(Ahora);
        var firma = FirmaEsperada($"id:otra;request-id:{RequestId};ts:{ts};");

        Assert.Equal(
            MotivoDeRechazoDeFirma.NoCoincide,
            FirmaDeWebhook.Validar(Encabezado(ts, firma), RequestId, OrdenId, Secreto, Ahora).Motivo);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(63)]
    public void Cambiar_un_solo_caracter_en_cualquier_posicion_invalida_la_firma(int posicion)
    {
        var ts = Segundos(Ahora);
        var firma = FirmaEsperada($"id:{OrdenId.ToLowerInvariant()};request-id:{RequestId};ts:{ts};").ToCharArray();
        firma[posicion] = firma[posicion] == '0' ? '1' : '0';

        Assert.Equal(
            MotivoDeRechazoDeFirma.NoCoincide,
            FirmaDeWebhook.Validar(Encabezado(ts, new string(firma)), RequestId, OrdenId, Secreto, Ahora).Motivo);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("zz")]
    [InlineData("0123")]
    public void Una_firma_que_no_es_hexadecimal_de_32_bytes_no_coincide(string v1)
    {
        Assert.Equal(
            MotivoDeRechazoDeFirma.NoCoincide,
            FirmaDeWebhook.Validar(Encabezado(Segundos(Ahora), v1), RequestId, OrdenId, Secreto, Ahora).Motivo);
    }

    [Fact]
    public void La_firma_en_hexadecimal_con_mayusculas_tambien_vale()
    {
        var ts = Segundos(Ahora);
        var firma = FirmaEsperada($"id:{OrdenId.ToLowerInvariant()};request-id:{RequestId};ts:{ts};").ToUpperInvariant();

        Assert.True(FirmaDeWebhook.Validar(Encabezado(ts, firma), RequestId, OrdenId, Secreto, Ahora).EsValida);
    }

    [Theory]
    [InlineData(-300)]
    [InlineData(300)]
    [InlineData(0)]
    public void Un_ts_dentro_de_los_cinco_minutos_se_acepta(int segundos)
    {
        var ts = Segundos(Ahora.AddSeconds(segundos));
        var firma = FirmaEsperada($"id:{OrdenId.ToLowerInvariant()};request-id:{RequestId};ts:{ts};");

        Assert.True(FirmaDeWebhook.Validar(Encabezado(ts, firma), RequestId, OrdenId, Secreto, Ahora).EsValida);
    }

    [Theory]
    [InlineData(-301)]
    [InlineData(301)]
    [InlineData(-86_400)]
    public void Un_ts_fuera_de_los_cinco_minutos_se_rechaza_aunque_la_firma_sea_correcta(int segundos)
    {
        var ts = Segundos(Ahora.AddSeconds(segundos));
        var firma = FirmaEsperada($"id:{OrdenId.ToLowerInvariant()};request-id:{RequestId};ts:{ts};");

        var resultado = FirmaDeWebhook.Validar(Encabezado(ts, firma), RequestId, OrdenId, Secreto, Ahora);

        Assert.False(resultado.EsValida);
        Assert.Equal(MotivoDeRechazoDeFirma.FueraDeTolerancia, resultado.Motivo);
    }

    [Fact]
    public void Un_ts_en_milisegundos_se_reconoce_por_su_magnitud()
    {
        var ts = Ahora.AddSeconds(-60).ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
        var firma = FirmaEsperada($"id:{OrdenId.ToLowerInvariant()};request-id:{RequestId};ts:{ts};");

        Assert.True(FirmaDeWebhook.Validar(Encabezado(ts, firma), RequestId, OrdenId, Secreto, Ahora).EsValida);
    }

    [Fact]
    public void Un_ts_en_milisegundos_fuera_de_tolerancia_se_rechaza()
    {
        var ts = Ahora.AddMinutes(-6).ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
        var firma = FirmaEsperada($"id:{OrdenId.ToLowerInvariant()};request-id:{RequestId};ts:{ts};");

        Assert.Equal(
            MotivoDeRechazoDeFirma.FueraDeTolerancia,
            FirmaDeWebhook.Validar(Encabezado(ts, firma), RequestId, OrdenId, Secreto, Ahora).Motivo);
    }

    [Fact]
    public void Encabezado_arma_el_formato_que_envia_mercado_pago()
    {
        Assert.Equal("ts=1764774000,v1=abc", FirmaDeWebhook.Encabezado("1764774000", "abc"));
    }

    [Fact]
    public void Sin_secreto_no_se_puede_validar()
    {
        Assert.Throws<ArgumentException>(() => FirmaDeWebhook.Validar("ts=1,v1=00", RequestId, OrdenId, "", Ahora));
    }
}
