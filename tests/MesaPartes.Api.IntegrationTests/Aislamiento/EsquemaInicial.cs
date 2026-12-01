using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Aislamiento;

/// <summary>
/// Apoyo de las pruebas de aislamiento de T029: prepara una base con los roles de T031 y la migración inicial de T038
/// aplicada por el migrador, y siembra filas con el propietario (superusuario) sin pasar por RLS.
/// </summary>
internal static class EsquemaInicial
{
    /// <summary>Crea la base con roles y aplica las migraciones de <see cref="MesaPartesDbContext"/> como migrador.</summary>
    public static async Task PrepararAsync(AccesorioPostgres postgres, string nombreDeBase, CancellationToken cancelacion)
    {
        await postgres.CrearBaseConRolesAsync(nombreDeBase, cancelacion);

        var opciones = new DbContextOptionsBuilder<MesaPartesDbContext>()
            .UseNpgsql(postgres.CadenaDeConexionPara(nombreDeBase, RolDeBaseDeDatos.Migrador))
            .Options;
        using var contexto = new MesaPartesDbContext(opciones, new ContextoDeInstitucion(), new RelojSimulado());
        await contexto.Database.MigrateAsync(cancelacion);

        // La migración siembra los textos legales con la hora real (now()), pero la API de las pruebas consulta los
        // vigentes con el reloj simulado: una vez pasado ese instante real, ningún texto estaría vigente y el registro
        // fallaría según el día de ejecución. La vigencia se fija un día antes del inicio del reloj simulado.
        await using var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(nombreDeBase, RolDeBaseDeDatos.Propietario));
        await conexion.OpenAsync(cancelacion);
        await using var comando = new NpgsqlCommand("UPDATE textos_legales SET vigente_desde = @desde", conexion);
        comando.Parameters.AddWithValue("desde", RelojSimulado.InicioPorDefecto.AddDays(-1));
        await comando.ExecuteNonQueryAsync(cancelacion);
    }

    /// <summary>
    /// Siembra una invitación (tabla por institución con <c>institucion_id</c> obligatorio) como superusuario, sin RLS y
    /// sin disparar las claves foráneas. Si T038 cambia las columnas, se ajusta aquí.
    /// </summary>
    public static async Task SembrarInvitacionAsync(
        AccesorioPostgres postgres, string nombreDeBase, Guid institucionId, CancellationToken cancelacion)
    {
        await using var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(nombreDeBase, RolDeBaseDeDatos.Propietario));
        await conexion.OpenAsync(cancelacion);
        await using var comando = new NpgsqlCommand(
            """
            SET session_replication_role = replica;
            INSERT INTO invitaciones
                (id, institucion_id, nombres, correo, correo_idx, rol, token_hash, expira_en, creada_por)
            VALUES
                (gen_random_uuid(), @institucion, '\x00'::bytea, '\x00'::bytea, 'indice', 'administrador_institucion',
                 gen_random_uuid()::text, now() + interval '72 hours', gen_random_uuid());
            """, conexion);
        comando.Parameters.AddWithValue("institucion", institucionId);
        await comando.ExecuteNonQueryAsync(cancelacion);
    }
}
