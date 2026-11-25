using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Soporte;

/// <summary>
/// Corrección del fallo de CI 53300 (sin conexiones libres): las cadenas de prueba limitan su grupo de Npgsql y, tras liberar
/// los grupos, no queda ninguna conexión abierta contra las bases de las clases anteriores. Si una clase deja un
/// <c>DbContext</c>, una fábrica o una conexión sin liberar, esta comprobación lo detecta.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class ConexionesDePruebasTests(AccesorioPostgres postgres)
{
    [Fact]
    public void Las_cadenas_de_prueba_limitan_el_grupo_de_conexiones()
    {
        foreach (var rol in Enum.GetValues<RolDeBaseDeDatos>())
        {
            var cadena = new NpgsqlConnectionStringBuilder(postgres.CadenaDeConexionPara("cualquiera", rol));
            Assert.Equal(AccesorioPostgres.TamanoMaximoDelGrupo, cadena.MaxPoolSize);
            Assert.Equal(0, cadena.MinPoolSize);
        }

        Assert.Equal(AccesorioPostgres.TamanoMaximoDelGrupo, new NpgsqlConnectionStringBuilder(postgres.CadenaDeConexion).MaxPoolSize);
    }

    [Fact]
    public async Task Al_liberar_los_grupos_no_queda_ninguna_conexion_abierta_de_clases_anteriores()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        var abiertas = int.MaxValue;

        // El cierre de las conexiones del servidor es asíncrono: se da un margen breve antes de dar la fuga por cierta.
        for (var intento = 0; intento < 20 && abiertas > 0; intento++)
        {
            AccesorioPostgres.LiberarGruposDeConexiones();
            abiertas = await postgres.ContarConexionesAbiertasAsync(cancelacion);
            if (abiertas > 0)
            {
                await Task.Delay(250, cancelacion);
            }
        }

        Assert.True(abiertas == 0, $"Quedan {abiertas} conexiones abiertas contra bases de pruebas: alguna clase no liberó sus recursos.");
    }
}
