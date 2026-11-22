using DotNet.Testcontainers.Containers;
using Testcontainers.PostgreSql;

namespace MesaPartes.Api.IntegrationTests.Soporte;

/// <summary>
/// Accesorio compartido: levanta un PostgreSQL real en un contenedor por colección de pruebas.
/// T031 lo ampliará con los roles de base de datos (mpv_migrador, mpv_app, mpv_hangfire) y RLS.
/// Las pruebas de la colección <see cref="ColeccionPostgres.Nombre"/> reciben esta instancia.
/// </summary>
public sealed class AccesorioPostgres : IAsyncLifetime
{
    private readonly PostgreSqlContainer _contenedor = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("mesapartes_pruebas")
        .Build();

    /// <summary>Cadena de conexión del contenedor (propietario de la base de datos).</summary>
    public string CadenaDeConexion => _contenedor.GetConnectionString();

    /// <summary>Ejecuta un script SQL con psql dentro del contenedor y devuelve su resultado.</summary>
    public async Task<ExecResult> EjecutarScriptAsync(string sql, CancellationToken cancelacion = default)
        => await _contenedor.ExecScriptAsync(sql, cancelacion);

    public async ValueTask InitializeAsync() => await _contenedor.StartAsync();

    public async ValueTask DisposeAsync() => await _contenedor.DisposeAsync();
}

/// <summary>Colección que comparte un único contenedor de PostgreSQL entre sus clases de prueba.</summary>
[CollectionDefinition(Nombre)]
public sealed class ColeccionPostgres : ICollectionFixture<AccesorioPostgres>
{
    public const string Nombre = "Postgres";
}
