using System.Net;
using System.Reflection;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static MesaPartes.Api.IntegrationTests.Registro.ApoyoDeRegistro;

namespace MesaPartes.Api.IntegrationTests.Aislamiento;

/// <summary>
/// T105, base de datos con todas las entidades (FR-033, RNF-13): con datos reales de dos instituciones (registro, casilla,
/// aceptaciones, sesiones, mensajes e invitaciones sembrados por los flujos de la API) recorre <b>cada tabla con
/// <c>institucion_id</c></b> que existe en el esquema y comprueba, con el rol de la aplicación y SQL directo: solo se ven las
/// filas de la institución del contexto, sin variable o con el contexto de plataforma no se ve ninguna, no se puede escribir ni
/// borrar sobre filas ajenas, <c>IgnoreQueryFilters</c> de EF Core no las trae y una conexión devuelta al grupo no conserva el
/// contexto. Como la lista de tablas sale del esquema, una tabla nueva queda cubierta sola.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class RlsCompletoTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    /// <summary>Tablas de plataforma que llevan <c>institucion_id</c> pero tienen su propio rol y política (P021, P022).</summary>
    private static readonly string[] TablasDePlataforma = ["claves_institucion"];

    private EscenarioDeInvitaciones _escenario = null!;
    private List<string> _tablas = [];

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);

        await RegistrarAsync(new Datos(), Subdominio);
        await RegistrarAsync(new Datos("70123456", "Rosa Mamani Condori", "rosa.mamani@gmail.com", "999111222"), OtroSubdominio);
        await _escenario.IniciarAsync(new Datos("41234567", "Luis Paredes Rojas", "luis.paredes@gmail.com", "933444555"), Subdominio);
        await _escenario.IniciarAsync(new Datos("42345678", "Ana Torres Vega", "ana.torres@gmail.com", "944555666"), OtroSubdominio);
        await _escenario.CrearInvitacionAsync(_escenario.InstitucionA, "mesa_partes", "Pedro Salas", "pedro.salas@colegio.pe");
        await _escenario.EnviarMensajesPendientesAsync();

        await using var conexion = await _escenario.AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand(
            // Solo tablas base: la vista `auditoria_plataforma` (T049) muestra por diseño los eventos de todas las instituciones
            // al contexto de plataforma, sin datos personales, y su propia prueba vive con la auditoría.
            "SELECT DISTINCT c.table_name FROM information_schema.columns c " +
            "JOIN information_schema.tables t ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE' " +
            "WHERE c.table_schema = 'public' AND c.column_name = 'institucion_id' ORDER BY c.table_name",
            conexion);
        await using var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await lector.ReadAsync(TestContext.Current.CancellationToken))
        {
            var tabla = lector.GetString(0);
            if (!TablasDePlataforma.Contains(tabla))
            {
                _tablas.Add(tabla);
            }
        }
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    private async Task RegistrarAsync(Datos datos, string subdominio)
    {
        var registro = await RegistroIdAsync(await _escenario.IniciarAsync(datos, subdominio));
        var (correo, celular) = await _escenario.CodigosAsync();
        Assert.Equal(HttpStatusCode.Created, (await _escenario.VerificarAsync(registro, correo, celular, subdominio)).StatusCode);
    }

    private Task<long> FilasDeAsync(string tabla, Guid institucion)
        => _escenario.ContarAsync($"SELECT count(*) FROM {tabla} WHERE institucion_id = '{institucion}'");

    private static async Task<long> EscalarAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task Los_flujos_de_la_API_siembran_datos_de_las_dos_instituciones_en_las_tablas_principales()
    {
        // La regla no puede pasar de forma vacía: las tablas con datos de ambas instituciones son las que prueban el aislamiento.
        var conDatosDeAmbas = new List<string>();
        foreach (var tabla in _tablas)
        {
            if (await FilasDeAsync(tabla, _escenario.InstitucionA) > 0 && await FilasDeAsync(tabla, _escenario.InstitucionB) > 0)
            {
                conDatosDeAmbas.Add(tabla);
            }
        }

        foreach (var esperada in new[] { "usuarios", "casillas", "aceptaciones", "sesiones" })
        {
            Assert.Contains(esperada, conDatosDeAmbas);
        }

        Assert.True(conDatosDeAmbas.Count >= 6, "Tablas con datos de ambas instituciones: " + string.Join(", ", conDatosDeAmbas));
    }

    [Fact]
    public async Task Con_el_contexto_de_una_institucion_cada_tabla_muestra_solo_sus_filas_aun_con_SQL_directo()
    {
        await using var comoA = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionA);
        var problemas = new List<string>();
        foreach (var tabla in _tablas)
        {
            var visibles = await EscalarAsync(comoA, $"SELECT count(*) FROM {tabla}");
            var propias = await FilasDeAsync(tabla, _escenario.InstitucionA);
            var ajenas = await EscalarAsync(comoA, $"SELECT count(*) FROM {tabla} WHERE institucion_id = '{_escenario.InstitucionB}'");
            if (ajenas != 0 || visibles != propias)
            {
                problemas.Add($"{tabla}: visibles {visibles}, propias {propias}, ajenas {ajenas}");
            }
        }

        Assert.True(problemas.Count == 0, string.Join("; ", problemas));
    }

    [Fact]
    public async Task Sin_variable_o_con_el_contexto_de_plataforma_ninguna_tabla_de_institucion_devuelve_filas()
    {
        var problemas = new List<string>();
        await using (var sinVariable = await _escenario.AbrirComoAplicacionSinContextoAsync())
        {
            foreach (var tabla in _tablas)
            {
                var filas = await EscalarAsync(sinVariable, $"SELECT count(*) FROM {tabla}");
                if (filas != 0)
                {
                    problemas.Add($"{tabla} sin variable: {filas} filas");
                }
            }
        }

        await using (var comoPlataforma = await _escenario.AbrirComoAplicacionAsync("plataforma", null))
        {
            foreach (var tabla in _tablas)
            {
                var filas = await EscalarAsync(comoPlataforma, $"SELECT count(*) FROM {tabla} WHERE institucion_id IS NOT NULL");
                if (filas != 0)
                {
                    problemas.Add($"{tabla} con el contexto de plataforma: {filas} filas");
                }
            }
        }

        Assert.True(problemas.Count == 0, string.Join("; ", problemas));
    }

    [Fact]
    public async Task Con_el_contexto_de_una_institucion_no_se_puede_modificar_ni_borrar_ni_traspasar_filas_de_otra()
    {
        var antes = new Dictionary<string, (long A, long B)>();
        foreach (var tabla in _tablas)
        {
            antes[tabla] = (await FilasDeAsync(tabla, _escenario.InstitucionA), await FilasDeAsync(tabla, _escenario.InstitucionB));
        }

        await using var comoA = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionA);
        var problemas = new List<string>();
        foreach (var tabla in _tablas)
        {
            // Borrar o actualizar filas de B no afecta a ninguna; traspasar filas de A hacia B viola la política o los permisos.
            var borradas = await EjecutarAsync(comoA, $"DELETE FROM {tabla} WHERE institucion_id = '{_escenario.InstitucionB}'");
            var actualizadas = await EjecutarAsync(comoA, $"UPDATE {tabla} SET institucion_id = '{_escenario.InstitucionB}' WHERE institucion_id = '{_escenario.InstitucionB}'");
            var traspasadas = await EjecutarAsync(comoA, $"UPDATE {tabla} SET institucion_id = '{_escenario.InstitucionB}'");
            if (borradas != 0 || actualizadas != 0 || traspasadas != 0)
            {
                problemas.Add($"{tabla}: borradas {borradas}, actualizadas {actualizadas}, traspasadas {traspasadas}");
            }
        }

        foreach (var tabla in _tablas)
        {
            Assert.Equal(antes[tabla], (await FilasDeAsync(tabla, _escenario.InstitucionA), await FilasDeAsync(tabla, _escenario.InstitucionB)));
        }

        Assert.True(problemas.Count == 0, string.Join("; ", problemas));
    }

    [Fact]
    public async Task IgnoreQueryFilters_no_trae_filas_de_otra_institucion_en_ninguna_entidad_con_institucion()
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var contar = typeof(RlsCompletoTests).GetMethod(nameof(ContarSinFiltrosAsync), BindingFlags.NonPublic | BindingFlags.Static)!;
        var problemas = new List<string>();
        var comprobadas = 0;

        foreach (var entidad in db.Model.GetEntityTypes().Where(e => !e.IsOwned() && e.FindPrimaryKey() is not null && e.GetTableName() is not null))
        {
            var tabla = entidad.GetTableName()!;
            if (!_tablas.Contains(tabla))
            {
                continue;
            }

            var sinFiltros = await (Task<int>)contar.MakeGenericMethod(entidad.ClrType).Invoke(null, [db])!;
            var propias = await FilasDeAsync(tabla, _escenario.InstitucionA);
            comprobadas++;
            if (sinFiltros != propias)
            {
                problemas.Add($"{entidad.ClrType.Name} ({tabla}): IgnoreQueryFilters devuelve {sinFiltros} y las propias son {propias}");
            }
        }

        Assert.True(comprobadas >= 8, $"Se comprobaron solo {comprobadas} entidades.");
        Assert.True(problemas.Count == 0, string.Join("; ", problemas));
    }

    [Fact]
    public async Task Una_conexion_devuelta_al_grupo_no_conserva_el_contexto_de_la_institucion_en_ninguna_tabla()
    {
        int primera;
        await using (var comoA = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionA))
        {
            primera = comoA.ProcessID;
            Assert.True(await EscalarAsync(comoA, "SELECT count(*) FROM casillas") > 0);
        }

        await using var reutilizada = await _escenario.AbrirComoAplicacionSinContextoAsync();
        Assert.Equal(primera, reutilizada.ProcessID); // la misma conexión física: la prueba no es vacía
        foreach (var tabla in _tablas)
        {
            Assert.Equal(0, await EscalarAsync(reutilizada, $"SELECT count(*) FROM {tabla}"));
        }
    }

    private static async Task<int> EjecutarAsync(NpgsqlConnection conexion, string sql)
    {
        try
        {
            await using var comando = new NpgsqlCommand(sql, conexion);
            return await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
        catch (PostgresException ex) when (ex.SqlState == "42501")
        {
            return 0; // la política o los permisos lo impidieron: es el resultado esperado
        }
    }

    private static Task<int> ContarSinFiltrosAsync<T>(MesaPartesDbContext db)
        where T : class
        => db.Set<T>().IgnoreQueryFilters().CountAsync(TestContext.Current.CancellationToken);
}
