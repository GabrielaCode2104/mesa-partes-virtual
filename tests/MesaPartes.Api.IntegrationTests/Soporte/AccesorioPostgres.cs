using System.Security.Cryptography;
using DotNet.Testcontainers.Containers;
using Npgsql;
using Testcontainers.PostgreSql;

namespace MesaPartes.Api.IntegrationTests.Soporte;

/// <summary>Roles de base de datos de la aplicación (R-02) más el propietario del contenedor.</summary>
public enum RolDeBaseDeDatos
{
    /// <summary>Superusuario del contenedor de pruebas; solo para preparar bases y comprobar resultados.</summary>
    Propietario,

    /// <summary>Dueño de las tablas y de sus políticas RLS; ejecuta las migraciones.</summary>
    Migrador,

    /// <summary>Rol de la API: sin BYPASSRLS y sin ser dueño de las tablas.</summary>
    Aplicacion,

    /// <summary>Rol de Hangfire: solo ve su propio esquema.</summary>
    Hangfire,

    /// <summary>Rol del servicio de cifrado: el único con permisos sobre <c>claves_institucion</c> (P022).</summary>
    Cifrado,
}

/// <summary>
/// Accesorio compartido: levanta un PostgreSQL real en un contenedor por colección de pruebas y crea los roles
/// <c>mpv_migrador</c>, <c>mpv_app</c>, <c>mpv_hangfire</c> y <c>mpv_cifrado</c> con el mismo <c>roles.sql</c> de producción (T031).
/// Las contraseñas de los roles se generan al azar en cada ejecución y viven solo en memoria.
/// Las pruebas de la colección <see cref="ColeccionPostgres.Nombre"/> reciben esta instancia.
/// </summary>
public sealed class AccesorioPostgres : IAsyncLifetime
{
    private const string BaseInicial = "mesapartes_pruebas";

    private readonly PostgreSqlContainer _contenedor = new PostgreSqlBuilder("postgres:18")
        .WithDatabase(BaseInicial)
        // Margen adicional: la corrección real es limitar y liberar los grupos de Npgsql (ver LimitarGrupo).
        .WithCommand("-c", "max_connections=300")
        // Margen sobre los 64 MB de /dev/shm de Docker; la corrección real es borrar cada base al terminar (ver EliminarBaseAsync).
        .WithCreateParameterModifier(parametros => parametros.HostConfig!.ShmSize = MemoriaCompartidaEnBytes)
        .Build();

    private readonly Dictionary<RolDeBaseDeDatos, string> _contrasenas = new()
    {
        [RolDeBaseDeDatos.Migrador] = ContrasenaAleatoria(),
        [RolDeBaseDeDatos.Aplicacion] = ContrasenaAleatoria(),
        [RolDeBaseDeDatos.Hangfire] = ContrasenaAleatoria(),
        [RolDeBaseDeDatos.Cifrado] = ContrasenaAleatoria(),
    };

    private static readonly Dictionary<RolDeBaseDeDatos, string> Usuarios = new()
    {
        [RolDeBaseDeDatos.Migrador] = "mpv_migrador",
        [RolDeBaseDeDatos.Aplicacion] = "mpv_app",
        [RolDeBaseDeDatos.Hangfire] = "mpv_hangfire",
        [RolDeBaseDeDatos.Cifrado] = "mpv_cifrado",
    };

    /// <summary>Cadena de conexión del contenedor como propietario (superusuario) de la base inicial.</summary>
    public string CadenaDeConexion => LimitarGrupo(new NpgsqlConnectionStringBuilder(_contenedor.GetConnectionString())).ConnectionString;

    /// <summary>Tamaño máximo del grupo de conexiones de cada cadena de prueba.</summary>
    public const int TamanoMaximoDelGrupo = 3;

    /// <summary>
    /// Limita el grupo de Npgsql de una cadena de prueba: pocas conexiones y cierre rápido de las inactivas, para que las
    /// decenas de bases y roles de la suite no agoten <c>max_connections</c> del contenedor.
    /// </summary>
    private static NpgsqlConnectionStringBuilder LimitarGrupo(NpgsqlConnectionStringBuilder cadena)
    {
        cadena.MaxPoolSize = TamanoMaximoDelGrupo;
        cadena.MinPoolSize = 0;
        cadena.ConnectionIdleLifetime = 2;
        cadena.ConnectionPruningInterval = 1;
        return cadena;
    }

    /// <summary>Cierra los grupos de conexiones abiertos contra bases de pruebas anteriores.</summary>
    public static void LiberarGruposDeConexiones() => NpgsqlConnection.ClearAllPools();

    /// <summary>
    /// Cuenta las conexiones de clientes abiertas contra las bases de pruebas (todas menos la inicial y la de esta consulta).
    /// Sirve para detectar recursos que una clase de prueba no liberó.
    /// </summary>
    public async Task<int> ContarConexionesAbiertasAsync(CancellationToken cancelacion = default)
    {
        var cadena = new NpgsqlConnectionStringBuilder(_contenedor.GetConnectionString()) { Pooling = false };
        await using var conexion = new NpgsqlConnection(cadena.ConnectionString);
        await conexion.OpenAsync(cancelacion);
        await using var comando = new NpgsqlCommand(
            """
            SELECT count(*) FROM pg_stat_activity
            WHERE backend_type = 'client backend' AND datname IS NOT NULL
              AND datname <> @inicial AND pid <> pg_backend_pid();
            """, conexion);
        comando.Parameters.AddWithValue("inicial", BaseInicial);
        return (int)(long)(await comando.ExecuteScalarAsync(cancelacion))!;
    }

    /// <summary>Tamaño de <c>/dev/shm</c> del contenedor: Docker da 64 MB por defecto.</summary>
    public const long MemoriaCompartidaEnBytes = 256L * 1024 * 1024;

    /// <summary>Cuenta las bases de pruebas que existen en el servidor (todas menos la inicial, <c>postgres</c> y las plantillas).</summary>
    public async Task<int> ContarBasesDePruebaAsync(CancellationToken cancelacion = default)
    {
        var cadena = new NpgsqlConnectionStringBuilder(_contenedor.GetConnectionString()) { Pooling = false };
        await using var conexion = new NpgsqlConnection(cadena.ConnectionString);
        await conexion.OpenAsync(cancelacion);
        await using var comando = new NpgsqlCommand(
            "SELECT count(*) FROM pg_database WHERE NOT datistemplate AND datname NOT IN (@inicial, 'postgres');", conexion);
        comando.Parameters.AddWithValue("inicial", BaseInicial);
        return (int)(long)(await comando.ExecuteScalarAsync(cancelacion))!;
    }

    /// <summary>Tamaño en bytes de <c>/dev/shm</c> dentro del contenedor.</summary>
    public async Task<long> MemoriaCompartidaEnBytesAsync(CancellationToken cancelacion = default)
    {
        var resultado = await _contenedor.ExecAsync(["df", "-B1", "--output=size", "/dev/shm"], cancelacion);
        return long.Parse(resultado.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries)[1].Trim(), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Borra una base de pruebas al terminar su prueba. Cada prueba crea su propia base, y si quedaran vivas las estadísticas
    /// de sus tablas, que PostgreSQL guarda en memoria compartida dinámica, llenarían <c>/dev/shm</c> («could not resize shared
    /// memory segment»). Primero se cierran los grupos de Npgsql; <c>FORCE</c> termina las conexiones que alguna prueba no cerró.
    /// </summary>
    public async Task EliminarBaseAsync(string nombre, CancellationToken cancelacion = default)
    {
        LiberarGruposDeConexiones();
        await EjecutarEnBaseAsync(BaseInicial, $"DROP DATABASE IF EXISTS {nombre} WITH (FORCE);", cancelacion);
    }

    /// <summary>Cadena de conexión a una base con el rol indicado.</summary>
    public string CadenaDeConexionPara(string baseDeDatos, RolDeBaseDeDatos rol)
    {
        var cadena = LimitarGrupo(new NpgsqlConnectionStringBuilder(_contenedor.GetConnectionString()) { Database = baseDeDatos });
        if (rol != RolDeBaseDeDatos.Propietario)
        {
            cadena.Username = Usuarios[rol];
            cadena.Password = _contrasenas[rol];
        }

        return cadena.ConnectionString;
    }

    /// <summary>Ejecuta un script SQL con psql dentro del contenedor y devuelve su resultado.</summary>
    public async Task<ExecResult> EjecutarScriptAsync(string sql, CancellationToken cancelacion = default)
        => await _contenedor.ExecScriptAsync(sql, cancelacion);

    /// <summary>Crea una base nueva y le aplica <c>roles.sql</c> (los privilegios por defecto son de cada base).</summary>
    public async Task CrearBaseConRolesAsync(string nombre, CancellationToken cancelacion = default)
    {
        // Las clases de la colección corren una tras otra: los grupos de las anteriores ya no se usan.
        LiberarGruposDeConexiones();
        await EjecutarEnBaseAsync(BaseInicial, $"CREATE DATABASE {nombre};", cancelacion);
        await EjecutarEnBaseAsync(nombre, LeerRolesSql(), cancelacion);
    }

    /// <summary>Vuelve a aplicar <c>roles.sql</c> en una base (el script es idempotente).</summary>
    public Task AplicarRolesAsync(string baseDeDatos, CancellationToken cancelacion = default)
        => EjecutarEnBaseAsync(baseDeDatos, LeerRolesSql(), cancelacion);

    /// <summary>Ejecuta SQL como propietario en la base indicada y falla si psql informa un error.</summary>
    public async Task EjecutarEnBaseAsync(string baseDeDatos, string sql, CancellationToken cancelacion = default)
    {
        var resultado = await _contenedor.ExecAsync(
            ["psql", "--username", "postgres", "--dbname", baseDeDatos, "-v", "ON_ERROR_STOP=1", "-c", sql],
            cancelacion);
        if (resultado.ExitCode != 0)
        {
            throw new InvalidOperationException($"psql falló en {baseDeDatos}: {resultado.Stderr}");
        }
    }

    public async ValueTask InitializeAsync()
    {
        await _contenedor.StartAsync();
        await EjecutarEnBaseAsync(BaseInicial, LeerRolesSql());
        foreach (var (rol, contrasena) in _contrasenas)
        {
            await EjecutarEnBaseAsync(BaseInicial, $"ALTER ROLE {Usuarios[rol]} PASSWORD '{contrasena}';");
        }
    }

    public async ValueTask DisposeAsync() => await _contenedor.DisposeAsync();

    private static string ContrasenaAleatoria() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    private static string LeerRolesSql() => LeerScript("roles.sql");

    /// <summary>Contenido de un script de <c>Persistencia/Scripts</c> de Infrastructure.</summary>
    public static string LeerScript(string nombre)
    {
        var carpeta = new DirectoryInfo(AppContext.BaseDirectory);
        while (carpeta is not null && !File.Exists(Path.Combine(carpeta.FullName, "MesaPartes.slnx")))
        {
            carpeta = carpeta.Parent;
        }

        var raiz = carpeta?.FullName
            ?? throw new InvalidOperationException("No se encontró MesaPartes.slnx desde " + AppContext.BaseDirectory);
        return File.ReadAllText(Path.Combine(raiz, "src", "MesaPartes.Infrastructure", "Persistencia", "Scripts", nombre));
    }
}

/// <summary>Colección que comparte un único contenedor de PostgreSQL entre sus clases de prueba.</summary>
[CollectionDefinition(Nombre)]
public sealed class ColeccionPostgres : ICollectionFixture<AccesorioPostgres>
{
    public const string Nombre = "Postgres";
}
