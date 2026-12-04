using System.Security.Cryptography;
using MesaPartes.Api.IntegrationTests.Aislamiento;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Infrastructure.Cifrado;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Cifrado;

/// <summary>
/// Comprueba que las claves de <c>claves_institucion</c> se guardan envueltas con la clave maestra y nunca en claro
/// (R-05, P022, T042). Se escribió en T042 con <c>Skip</c> porque necesitaba la migración inicial y el rol
/// <c>mpv_cifrado</c>; T038 retiró la marca y el repositorio usa ahora la conexión de ese rol.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class ClavesEnvueltasTests(AccesorioPostgres postgres)
{
    [Fact]
    public async Task Las_claves_de_una_institucion_se_guardan_envueltas_y_solo_se_recuperan_con_la_clave_maestra()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        var baseDeDatos = "claves_envueltas_" + Guid.NewGuid().ToString("N")[..12];
        await EsquemaInicial.PrepararAsync(postgres, baseDeDatos, cancelacion);
        var institucion = Guid.CreateVersion7();
        await SembrarInstitucionAsync(baseDeDatos, institucion, cancelacion);

        var claveMaestra = RandomNumberGenerator.GetBytes(32);
        var envoltura = new EnvolturaLocalDeClaveMaestra(claveMaestra);
        var opciones = new DbContextOptionsBuilder<ClavesDbContext>()
            .UseNpgsql(postgres.CadenaDeConexionPara(baseDeDatos, RolDeBaseDeDatos.Cifrado)) // el único rol con permisos
            .Options;
        var proveedor = new ProveedorDeClavesDeInstitucion(
            new RepositorioDeClaves(new PooledDbContextFactory<ClavesDbContext>(opciones)), envoltura, new RelojSimulado());

        var dek = proveedor.ObtenerClaveDeDatos(institucion, proveedor.VersionActiva(institucion));
        var claveDeIndice = proveedor.ObtenerClaveDeIndice(institucion);

        // Consulta directa a la tabla: lo guardado no contiene las claves en claro.
        await using var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(baseDeDatos, RolDeBaseDeDatos.Propietario));
        await conexion.OpenAsync(cancelacion);
        await using var comando = new NpgsqlCommand(
            "SELECT dek_envuelta, clave_indice_envuelta FROM claves_institucion WHERE institucion_id = @id", conexion);
        comando.Parameters.AddWithValue("id", institucion);
        await using var lector = await comando.ExecuteReaderAsync(cancelacion);
        Assert.True(await lector.ReadAsync(cancelacion));
        var dekGuardada = (byte[])lector["dek_envuelta"];
        var indiceGuardada = (byte[])lector["clave_indice_envuelta"];

        Assert.False(dekGuardada.AsSpan().IndexOf(dek) >= 0, "La DEK está guardada en claro.");
        Assert.False(indiceGuardada.AsSpan().IndexOf(claveDeIndice) >= 0, "La clave de índice está guardada en claro.");
        Assert.Equal(dek, envoltura.Desenvolver(dekGuardada, DatosAsociados(institucion, "datos")));
        Assert.Equal(claveDeIndice, envoltura.Desenvolver(indiceGuardada, DatosAsociados(institucion, "indice")));

        // Sin la clave maestra no se recuperan.
        var otraMaestra = new EnvolturaLocalDeClaveMaestra(RandomNumberGenerator.GetBytes(32));
        Assert.ThrowsAny<CryptographicException>(() => otraMaestra.Desenvolver(dekGuardada, DatosAsociados(institucion, "datos")));

        await postgres.EliminarBaseAsync(baseDeDatos, cancelacion);
    }

    private static byte[] DatosAsociados(Guid institucion, string proposito)
        => System.Text.Encoding.UTF8.GetBytes($"{institucion:N}|{proposito}|1");

    private async Task SembrarInstitucionAsync(string baseDeDatos, Guid id, CancellationToken cancelacion)
    {
        await using var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(baseDeDatos, RolDeBaseDeDatos.Propietario));
        await conexion.OpenAsync(cancelacion);
        await using var comando = new NpgsqlCommand(
            """
            INSERT INTO instituciones (id, nombre, tipo, subdominio, estado, color_institucional, creada_en, actualizada_en)
            VALUES (@id, 'Institución de prueba', 'publica', 'claves-envueltas', 'activa', '#1F3A5F', now(), now());
            """, conexion);
        comando.Parameters.AddWithValue("id", id);
        await comando.ExecuteNonQueryAsync(cancelacion);
    }
}
