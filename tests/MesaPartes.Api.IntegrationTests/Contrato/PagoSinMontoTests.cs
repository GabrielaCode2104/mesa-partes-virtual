namespace MesaPartes.Api.IntegrationTests.Contrato;

/// <summary>
/// T260 (FR-217, principio IV): en el contrato del módulo 2, <c>iniciarPago</c> no admite cuerpo (ningún monto, moneda ni
/// trámite del cliente) y ningún esquema de entrada de pagos tiene monto.
/// </summary>
public sealed class PagoSinMontoTests
{
    private static string Contrato()
    {
        var carpeta = new DirectoryInfo(AppContext.BaseDirectory);
        while (carpeta is not null && !File.Exists(Path.Combine(carpeta.FullName, "MesaPartes.slnx")))
        {
            carpeta = carpeta.Parent;
        }

        Assert.NotNull(carpeta);
        return File.ReadAllText(Path.Combine(carpeta!.FullName, "specs", "002-tramites-pagos-derivacion", "contracts", "openapi.yaml"));
    }

    /// <summary>El bloque de la operación: desde su <c>operationId</c> hasta <c>responses:</c>.</summary>
    private static string Bloque(string contrato, string operacion)
    {
        var inicio = contrato.IndexOf($"operationId: {operacion}", StringComparison.Ordinal);
        Assert.True(inicio >= 0, $"No se encontró la operación {operacion}.");
        var fin = contrato.IndexOf("responses:", inicio, StringComparison.Ordinal);
        return contrato[inicio..fin];
    }

    [Fact]
    public void Iniciar_pago_no_admite_propiedades_en_el_cuerpo()
    {
        var bloque = Bloque(Contrato(), "iniciarPago");

        Assert.Contains("maxProperties: 0", bloque, StringComparison.Ordinal);
        Assert.Contains("additionalProperties: false", bloque, StringComparison.Ordinal);
        Assert.DoesNotContain("properties:", bloque.Replace("maxProperties", string.Empty, StringComparison.Ordinal).Replace("additionalProperties", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("monto")]
    [InlineData("moneda")]
    [InlineData("amount")]
    [InlineData("tramiteId")]
    public void Iniciar_pago_no_menciona_monto_moneda_ni_tramite_en_su_entrada(string campo)
    {
        var bloque = Bloque(Contrato(), "iniciarPago");
        var entrada = bloque[bloque.IndexOf("requestBody:", StringComparison.Ordinal)..];

        Assert.DoesNotContain(campo, entrada, StringComparison.OrdinalIgnoreCase);
    }
}
