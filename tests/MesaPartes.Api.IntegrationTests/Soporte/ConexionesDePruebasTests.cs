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

    // Corrección del fallo de CI «could not resize shared memory segment ... No space left on device»: las bases de prueba
    // se acumulaban sin borrarse y las estadísticas de sus tablas llenaban la memoria compartida dinámica (/dev/shm).

    [Fact]
    public async Task Al_liberar_un_escenario_su_base_se_borra_del_servidor()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        var antes = await postgres.ContarBasesDePruebaAsync(cancelacion);

        var escenario = await Invitaciones.EscenarioDeInvitaciones.CrearAsync(postgres);
        Assert.Equal(antes + 1, await postgres.ContarBasesDePruebaAsync(cancelacion));
        await escenario.DisposeAsync();

        Assert.Equal(antes, await postgres.ContarBasesDePruebaAsync(cancelacion));
    }

    [Fact]
    public async Task Una_base_con_una_conexion_aun_abierta_tambien_se_borra()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        var nombre = "soporte_" + Guid.NewGuid().ToString("N")[..16];
        await postgres.CrearBaseConRolesAsync(nombre, cancelacion);
        var antes = await postgres.ContarBasesDePruebaAsync(cancelacion);
        await using var olvidada = new NpgsqlConnection(postgres.CadenaDeConexionPara(nombre, RolDeBaseDeDatos.Propietario));
        await olvidada.OpenAsync(cancelacion);

        await postgres.EliminarBaseAsync(nombre, cancelacion);

        Assert.Equal(antes - 1, await postgres.ContarBasesDePruebaAsync(cancelacion));
    }

    [Fact]
    public async Task La_memoria_compartida_del_contenedor_tiene_margen_sobre_los_64_MB_de_Docker()
        => Assert.True(
            await postgres.MemoriaCompartidaEnBytesAsync(TestContext.Current.CancellationToken) >= AccesorioPostgres.MemoriaCompartidaEnBytes,
            "El contenedor de PostgreSQL sigue con el /dev/shm por defecto de Docker.");
}
