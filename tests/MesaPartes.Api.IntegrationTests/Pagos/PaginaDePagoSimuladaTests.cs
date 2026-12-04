using MesaPartes.Application.Pagos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Pagos.Simulacion;

namespace MesaPartes.Api.IntegrationTests.Pagos;

/// <summary>
/// T381 (FR-289, observación 22): la página de pago simulada de <c>/dev/mercadopago/checkout/{ordenId}</c> usa el estilo de la
/// aplicación (colores y tipografías del proyecto), lleva una franja visible «Simulación. No se cobra dinero real.» en todo el ancho
/// y dice «Elija el resultado» sin dos puntos. Solo se arma con una orden creada por la pasarela simulada, como en el flujo real.
/// </summary>
public sealed class PaginaDePagoSimuladaTests
{
    /// <summary>La página de la orden, creada con la pasarela simulada y servida por el simulador, igual que en el flujo real.</summary>
    private static async Task<string> PaginaAsync(string concepto = "Constancia de estudios", decimal monto = 15m)
    {
        var pasarela = new PasarelaSimulada();
        var ordenId = (await pasarela.CrearOrdenAsync(
            "token", new SolicitudDeOrden("REF-1", Dinero.Crear(monto).Valor, concepto, Guid.Parse("00000000-0000-0000-0000-00000000abc1"), "https://a.ejemplo.pe/pago/retorno"),
            TestContext.Current.CancellationToken)).OrdenId;
        // La página no usa el firmador, el repositorio ni el procesador de webhooks.
        var simulador = new SimuladorDeMercadoPago(pasarela, null!, null!, null!);
        return simulador.PaginaDePago(ordenId) ?? throw new InvalidOperationException("La orden creada debe tener página.");
    }

    [Fact]
    public async Task Lleva_la_franja_de_simulacion_visible_en_todo_el_ancho()
    {
        var pagina = await PaginaAsync();

        Assert.Contains("Simulación. No se cobra dinero real.", pagina, StringComparison.Ordinal);
        // La franja es lo primero que se ve: va antes del título y ocupa todo el ancho de la ventana.
        Assert.True(
            pagina.IndexOf("Simulación. No se cobra dinero real.", StringComparison.Ordinal) < pagina.IndexOf("<h1", StringComparison.Ordinal),
            "La franja debe ir antes del título.");
        Assert.Matches(@"\.franja\s*\{[^}]*width:\s*100%", pagina);
        Assert.Contains("role=\"note\"", pagina, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dice_Elija_el_resultado_sin_dos_puntos()
    {
        var pagina = await PaginaAsync();

        Assert.Contains("Elija el resultado", pagina, StringComparison.Ordinal);
        Assert.DoesNotContain("Elija el resultado:", pagina, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Usa_la_paleta_y_las_tipografias_de_la_aplicacion()
    {
        var pagina = await PaginaAsync();

        Assert.Contains("<style>", pagina, StringComparison.Ordinal);
        foreach (var color in new[] { "#f3ebdd", "#3b2a1a", "#7a2e22", "#2f4a3a", "#fbf6ec", "#c9b793" })
        {
            Assert.Contains(color, pagina, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("Libre Baskerville", pagina, StringComparison.Ordinal);
        Assert.Contains("Source Serif 4", pagina, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Los_tres_resultados_son_enlaces_con_el_aspecto_de_botones()
    {
        var pagina = await PaginaAsync();

        Assert.Contains("/resultado/aprobado\"", pagina, StringComparison.Ordinal);
        Assert.Contains("/resultado/rechazado\"", pagina, StringComparison.Ordinal);
        Assert.Contains("/resultado/pendiente\"", pagina, StringComparison.Ordinal);
        Assert.Matches(@"\.boton\s*\{", pagina);
        Assert.DoesNotContain("target=\"_blank\"", pagina, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Muestra_el_monto_y_el_concepto_y_escapa_el_concepto()
    {
        var pagina = await PaginaAsync(concepto: "<script>alert(1)</script>", monto: 15m);

        Assert.Contains("S/ 15.00", pagina, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>", pagina, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;", pagina, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sigue_siendo_una_pagina_en_espanol_con_un_solo_titulo()
    {
        var pagina = await PaginaAsync();

        Assert.Contains("<html lang=\"es\">", pagina, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(pagina, "<h1"));
        Assert.Contains("<meta name=\"viewport\"", pagina, StringComparison.Ordinal);
    }

    [Fact]
    public void Una_orden_inexistente_no_tiene_pagina()
    {
        var simulador = new SimuladorDeMercadoPago(new PasarelaSimulada(), null!, null!, null!);

        Assert.Null(simulador.PaginaDePago("NOEXISTE"));
    }
}
