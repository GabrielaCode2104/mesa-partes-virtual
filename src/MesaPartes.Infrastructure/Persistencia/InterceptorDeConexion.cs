using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>
/// Establece en cada conexión que abre EF Core las variables de sesión que usan las políticas RLS: <c>app.institucion_id</c>
/// y <c>app.contexto</c> («institucion», «plataforma» o «ninguno»), con <c>set_config</c> y parámetros, nunca
/// concatenados (R-02). Sin institución fijada deja el contexto en «ninguno» y la variable vacía: la base de datos no
/// devuelve filas. También prohíbe <c>No Reset On Close</c>, que dejaría las variables vivas al devolver la conexión al
/// grupo y las filtraría a otra solicitud. Es singleton (EF Core crea un proveedor interno por instancia de
/// interceptor); el contexto de institución lo toma del <see cref="MesaPartesDbContext"/> en uso.
/// </summary>
public sealed class InterceptorDeConexion : DbConnectionInterceptor
{
    private const string Instruccion =
        "SELECT set_config('app.institucion_id', @institucion, false), set_config('app.contexto', @contexto, false)";

    /// <summary>Lanza <see cref="InvalidOperationException"/> si la cadena usa <c>No Reset On Close</c>.</summary>
    public static void ValidarCadenaDeConexion(string? cadenaDeConexion)
    {
        if (string.IsNullOrWhiteSpace(cadenaDeConexion))
        {
            return;
        }

        if (new NpgsqlConnectionStringBuilder(cadenaDeConexion).NoResetOnClose)
        {
            throw new InvalidOperationException(
                "La cadena de conexión usa 'No Reset On Close', prohibido porque deja vivas las variables de sesión " +
                "de aislamiento entre solicitudes (R-02).");
        }
    }

    public override InterceptionResult ConnectionOpening(
        DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ValidarCadenaDeConexion(connection.ConnectionString);
        return base.ConnectionOpening(connection, eventData, result);
    }

    public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
        DbConnection connection, ConnectionEventData eventData, InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ValidarCadenaDeConexion(connection.ConnectionString);
        return base.ConnectionOpeningAsync(connection, eventData, result, cancellationToken);
    }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        using var comando = CrearComando(connection, eventData);
        comando.ExecuteNonQuery();
        base.ConnectionOpened(connection, eventData);
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        await using var comando = CrearComando(connection, eventData);
        await comando.ExecuteNonQueryAsync(cancellationToken);
        await base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
    }

    private static DbCommand CrearComando(DbConnection connection, ConnectionEndEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var (institucion, contexto) = ValoresDeSesion(eventData.Context);
        var comando = connection.CreateCommand();
        comando.CommandText = Instruccion;
        comando.Parameters.Add(Parametro(comando, "institucion", institucion));
        comando.Parameters.Add(Parametro(comando, "contexto", contexto));
        return comando;
    }

    private static (string Institucion, string Contexto) ValoresDeSesion(Microsoft.EntityFrameworkCore.DbContext? contexto)
    {
        if (contexto is not MesaPartesDbContext propio || !propio.Contexto.EstaFijado)
        {
            return (string.Empty, "ninguno");
        }

        return propio.Contexto.EsPlataforma
            ? (string.Empty, "plataforma")
            : (propio.Contexto.InstitucionId.ToString("D"), "institucion");
    }

    private static DbParameter Parametro(DbCommand comando, string nombre, string valor)
    {
        var parametro = comando.CreateParameter();
        parametro.ParameterName = nombre;
        parametro.Value = valor;
        return parametro;
    }
}
