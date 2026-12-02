using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Presentacion;

/// <summary>
/// T242 (FR-210, FR-212, R-204): número de expediente con PostgreSQL real. El contador por institución y año se incrementa en la
/// misma transacción que el expediente: sin huecos ni duplicados bajo concurrencia, independiente entre instituciones, con el año
/// de Lima, sin consumir número si la transacción se revierte, y con la clave de solicitud única por solicitante. La respuesta
/// <c>200</c> del reintento por la API la prueban T241 y T252. Fallan hasta que T251 cree las tablas y el contador.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class NumeroDeExpedienteTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);

    private EscenarioDeInvitaciones _escenario = null!;
    private Guid _tramiteA;
    private Guid _tramiteB;
    private Guid _solicitanteA;
    private Guid _solicitanteB;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);
        _tramiteA = await SiembraDePresentacion.SembrarTramiteAsync(_escenario, ApoyoDeAcceso.SubdominioA, null, "60000001", "a@ejemplo.pe");
        _tramiteB = await SiembraDePresentacion.SembrarTramiteAsync(_escenario, ApoyoDeAcceso.SubdominioB, _escenario.InstitucionB, "60000002", "b@ejemplo.pe");
        _solicitanteA = await _escenario.CrearUsuarioAsync(_escenario.InstitucionA, "70000001", "solicitante.a@ejemplo.pe");
        _solicitanteB = await _escenario.CrearUsuarioAsync(_escenario.InstitucionB, "70000002", "solicitante.b@ejemplo.pe");
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    private Task<NumeroDeExpediente> PresentarEnAAsync(DateTimeOffset? ahora = null, Guid? clave = null, bool revertir = false)
        => SiembraDePresentacion.PresentarAsync(_escenario, _escenario.InstitucionA, _tramiteA, _solicitanteA, clave ?? Guid.NewGuid(), ahora ?? Ahora, revertir);

    [Fact]
    public async Task Cincuenta_presentaciones_concurrentes_reciben_los_numeros_1_a_50_sin_huecos_ni_duplicados()
    {
        var numeros = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => Task.Run(() => PresentarEnAAsync())));

        Assert.Equal(Enumerable.Range(1, 50), numeros.Select(n => n.Numero).Order());
        Assert.All(numeros, n => Assert.Equal(2026, n.Anio));
        Assert.Equal(Enumerable.Range(1, 50).Select(n => (long)n), await NumerosGuardadosAsync(_escenario.InstitucionA, 2026));
        Assert.Equal(50, await _escenario.ContarAsync(
            $"SELECT ultimo FROM contadores_expediente WHERE institucion_id = '{_escenario.InstitucionA}' AND anio = 2026"));
    }

    [Fact]
    public async Task Dos_instituciones_empiezan_ambas_en_2026_000001()
    {
        var deA = await PresentarEnAAsync();
        var deB = await SiembraDePresentacion.PresentarAsync(_escenario, _escenario.InstitucionB, _tramiteB, _solicitanteB, Guid.NewGuid(), Ahora);
        var segundoDeA = await PresentarEnAAsync();

        Assert.Equal("2026-000001", deA.ToString());
        Assert.Equal("2026-000001", deB.ToString());
        Assert.Equal("2026-000002", segundoDeA.ToString());
    }

    [Fact]
    public async Task A_la_medianoche_de_Lima_del_1_de_enero_el_contador_empieza_otra_vez_en_1()
    {
        var ultimoDelAnio = await PresentarEnAAsync(new DateTimeOffset(2027, 1, 1, 4, 59, 59, TimeSpan.Zero)); // 23:59:59 del 31 en Lima
        var primeroDelAnio = await PresentarEnAAsync(new DateTimeOffset(2027, 1, 1, 5, 0, 0, TimeSpan.Zero)); // 00:00 del 1 en Lima
        var segundoDelAnio = await PresentarEnAAsync(new DateTimeOffset(2027, 1, 2, 15, 0, 0, TimeSpan.Zero));

        Assert.Equal("2026-000001", ultimoDelAnio.ToString());
        Assert.Equal("2027-000001", primeroDelAnio.ToString());
        Assert.Equal("2027-000002", segundoDelAnio.ToString());
    }

    [Fact]
    public async Task Una_presentacion_que_se_revierte_no_consume_numero()
    {
        var revertida = await PresentarEnAAsync(revertir: true);
        var siguiente = await PresentarEnAAsync();

        Assert.Equal(1, revertida.Numero);
        Assert.Equal(1, siguiente.Numero);
        Assert.Equal([1L], await NumerosGuardadosAsync(_escenario.InstitucionA, 2026));
    }

    [Fact]
    public async Task La_misma_clave_de_solicitud_no_crea_otro_expediente_y_el_primero_se_encuentra_por_ella()
    {
        var clave = Guid.NewGuid();
        var primero = await PresentarEnAAsync(clave: clave);

        var repetido = await Assert.ThrowsAsync<DbUpdateException>(() => PresentarEnAAsync(clave: clave));
        var siguiente = await PresentarEnAAsync();

        Assert.Equal("23505", Assert.IsType<PostgresException>(repetido.InnerException).SqlState); // índice único de la clave
        Assert.Equal(2, siguiente.Numero); // el intento repetido se revirtió y no consumió número
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var encontrado = await db.Set<Expediente>()
            .SingleAsync(e => e.SolicitanteId == _solicitanteA && e.ClaveSolicitud == clave, TestContext.Current.CancellationToken);
        Assert.Equal(primero.Numero, encontrado.Numero);
    }

    private async Task<IReadOnlyList<long>> NumerosGuardadosAsync(Guid institucion, int anio)
    {
        await using var conexion = await _escenario.AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand("SELECT numero FROM expedientes WHERE institucion_id = @i AND anio = @a ORDER BY numero", conexion);
        comando.Parameters.AddWithValue("i", institucion);
        comando.Parameters.AddWithValue("a", anio);
        var numeros = new List<long>();
        await using var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await lector.ReadAsync(TestContext.Current.CancellationToken))
        {
            numeros.Add(lector.GetInt32(0));
        }

        return numeros;
    }
}
