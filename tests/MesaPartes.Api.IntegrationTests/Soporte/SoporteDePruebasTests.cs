namespace MesaPartes.Api.IntegrationTests.Soporte;

/// <summary>Comprueba que el reloj simulado funciona como herramienta de pruebas.</summary>
public class RelojSimuladoTests
{
    [Fact]
    public void Avanzar_mueve_el_reloj_la_duracion_indicada()
    {
        var reloj = new RelojSimulado(new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero));

        reloj.Avanzar(TimeSpan.FromMinutes(10));

        Assert.Equal(new DateTimeOffset(2026, 12, 1, 8, 10, 0, TimeSpan.Zero), reloj.GetUtcNow());
    }

    [Fact]
    public void Fijar_establece_el_instante_exacto()
    {
        var reloj = new RelojSimulado();
        var instante = new DateTimeOffset(2027, 1, 15, 9, 30, 0, TimeSpan.Zero);

        reloj.Fijar(instante);

        Assert.Equal(instante, reloj.GetUtcNow());
    }
}

/// <summary>Comprueba que el accesorio de Testcontainers levanta un PostgreSQL real (requiere Docker).</summary>
[Collection(ColeccionPostgres.Nombre)]
public class AccesorioPostgresTests(AccesorioPostgres postgres)
{
    [Fact]
    public async Task El_contenedor_acepta_conexiones_y_responde_consultas()
    {
        var resultado = await postgres.EjecutarScriptAsync(
            "SELECT 'hola_' || (6 * 7);", TestContext.Current.CancellationToken);

        Assert.Equal(0, resultado.ExitCode);
        Assert.Contains("hola_42", resultado.Stdout);
    }
}
