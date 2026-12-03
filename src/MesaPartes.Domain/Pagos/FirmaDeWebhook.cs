using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MesaPartes.Domain.Pagos;

/// <summary>Por qué se rechazó una firma de webhook; solo se registra el motivo, nunca el cuerpo (R-202).</summary>
public enum MotivoDeRechazoDeFirma
{
    Ninguno,
    FaltaEncabezado,
    FormatoInvalido,
    FueraDeTolerancia,
    NoCoincide,
}

/// <summary>Resultado de validar el encabezado <c>x-signature</c>.</summary>
public sealed record ValidacionDeFirma(bool EsValida, MotivoDeRechazoDeFirma Motivo)
{
    public static readonly ValidacionDeFirma Valida = new(true, MotivoDeRechazoDeFirma.Ninguno);

    public static ValidacionDeFirma Rechazo(MotivoDeRechazoDeFirma motivo) => new(false, motivo);
}

/// <summary>
/// Firma de los webhooks de Mercado Pago (FR-219, R-202, R-222). El encabezado <c>x-signature</c> trae <c>ts=…,v1=…</c>; el
/// manifiesto es <c>id:{data.id};request-id:{x-request-id};ts:{ts};</c> (se omite la parte que falte, <c>data.id</c> en
/// minúsculas) y <c>v1</c> es su HMAC-SHA256 en hexadecimal con el secreto de webhook de la institución. La comparación es en
/// tiempo constante y <c>ts</c> debe estar a ±5 minutos del reloj del servidor; su unidad (segundos o milisegundos) se reconoce
/// por la magnitud. <b>La plantilla es la de los pagos de Mercado Pago y se confirma en el sandbox con T276 (R-222).</b>
/// </summary>
public static class FirmaDeWebhook
{
    /// <summary>Tolerancia de <c>ts</c> respecto del reloj del servidor (decisión del proyecto, R-202).</summary>
    public static readonly TimeSpan Tolerancia = TimeSpan.FromMinutes(5);

    // Una marca mayor que esto no cabe en segundos razonables (año 5138): se interpreta en milisegundos.
    private const long LimiteDeSegundos = 100_000_000_000;

    private const int BytesDeLaFirma = 32;

    /// <summary>Arma el manifiesto que se firma.</summary>
    public static string Manifiesto(string? dataId, string? requestId, string ts)
    {
        var texto = new StringBuilder();
        if (!string.IsNullOrEmpty(dataId))
        {
            texto.Append("id:").Append(dataId.ToLowerInvariant()).Append(';');
        }

        if (!string.IsNullOrEmpty(requestId))
        {
            texto.Append("request-id:").Append(requestId).Append(';');
        }

        texto.Append("ts:").Append(ts).Append(';');
        return texto.ToString();
    }

    /// <summary>HMAC-SHA256 del manifiesto con el secreto, en hexadecimal en minúsculas.</summary>
    public static string Calcular(string secreto, string manifiesto)
    {
        ArgumentException.ThrowIfNullOrEmpty(secreto);
        ArgumentNullException.ThrowIfNull(manifiesto);
        return Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secreto), Encoding.UTF8.GetBytes(manifiesto)));
    }

    /// <summary>Valor del encabezado <c>x-signature</c> tal como lo envía Mercado Pago.</summary>
    public static string Encabezado(string ts, string v1) => $"ts={ts},v1={v1}";

    /// <summary>Valida el encabezado con el secreto de la institución y el reloj del servidor.</summary>
    public static ValidacionDeFirma Validar(string? xSignature, string? xRequestId, string? dataId, string secreto, DateTimeOffset ahora)
    {
        ArgumentException.ThrowIfNullOrEmpty(secreto);

        if (string.IsNullOrWhiteSpace(xSignature))
        {
            return ValidacionDeFirma.Rechazo(MotivoDeRechazoDeFirma.FaltaEncabezado);
        }

        string? ts = null;
        string? v1 = null;
        foreach (var parte in xSignature.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var igual = parte.IndexOf('=', StringComparison.Ordinal);
            if (igual <= 0)
            {
                continue;
            }

            var clave = parte[..igual].Trim();
            var valor = parte[(igual + 1)..].Trim();
            if (clave == "ts")
            {
                ts = valor;
            }
            else if (clave == "v1")
            {
                v1 = valor;
            }
        }

        if (string.IsNullOrEmpty(ts) || string.IsNullOrEmpty(v1)
            || !long.TryParse(ts, NumberStyles.None, CultureInfo.InvariantCulture, out var marca))
        {
            return ValidacionDeFirma.Rechazo(MotivoDeRechazoDeFirma.FormatoInvalido);
        }

        var instante = marca >= LimiteDeSegundos
            ? DateTimeOffset.FromUnixTimeMilliseconds(marca)
            : DateTimeOffset.FromUnixTimeSeconds(marca);
        if ((ahora - instante).Duration() > Tolerancia)
        {
            return ValidacionDeFirma.Rechazo(MotivoDeRechazoDeFirma.FueraDeTolerancia);
        }

        var esperada = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secreto), Encoding.UTF8.GetBytes(Manifiesto(dataId, xRequestId, ts)));
        var recibida = DecodificarHex(v1);

        // Se compara siempre un arreglo de 32 bytes en tiempo constante, también cuando lo recibido no es hexadecimal.
        var coincide = CryptographicOperations.FixedTimeEquals(esperada, recibida ?? new byte[BytesDeLaFirma]) && recibida is not null;
        return coincide ? ValidacionDeFirma.Valida : ValidacionDeFirma.Rechazo(MotivoDeRechazoDeFirma.NoCoincide);
    }

    private static byte[]? DecodificarHex(string texto)
    {
        if (texto.Length != BytesDeLaFirma * 2)
        {
            return null;
        }

        try
        {
            return Convert.FromHexString(texto);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
