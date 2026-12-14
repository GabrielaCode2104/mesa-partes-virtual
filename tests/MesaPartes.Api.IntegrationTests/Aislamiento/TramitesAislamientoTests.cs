using System.Net;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Tramites;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Aislamiento;

/// <summary>
/// T221 (RNF-18, SC-207): aislamiento de <c>tramites</c>, <c>requisitos_tramite</c>, <c>pasos_ruta</c> y
/// <c>configuracion_tramites</c> con datos reales de dos instituciones: filtro de EF Core, <c>IgnoreQueryFilters</c> con RLS,
/// SQL directo con el rol de la aplicación, variable ausente y claves foráneas compuestas. Fallan hasta que T228 cree las tablas.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class TramitesAislamientoTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private static readonly string[] Tablas = ["tramites", "requisitos_tramite", "pasos_ruta", "configuracion_tramites"];

    private EscenarioDeInvitaciones _escenario = null!;
    private Guid _areaA;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);
        _areaA = await SembrarInstitucionAsync(ApoyoDeAcceso.SubdominioA, null, "60000001", "a@ejemplo.pe");
        await SembrarInstitucionAsync(ApoyoDeAcceso.SubdominioB, _escenario.InstitucionB, "60000002", "b@ejemplo.pe");
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task Con_la_variable_de_una_institucion_el_SQL_directo_solo_ve_sus_filas_en_las_cuatro_tablas()
    {
        await using var comoB = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionB);

        foreach (var tabla in Tablas)
        {
            Assert.Equal(1, await EscalarAsync(comoB, $"SELECT count(*) FROM {tabla}"));
            Assert.Equal(0, await EscalarAsync(comoB, $"SELECT count(*) FROM {tabla} WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        }
    }

    [Fact]
    public async Task Modificar_o_borrar_filas_de_otra_institucion_no_afecta_a_ninguna_y_insertar_una_viola_la_politica()
    {
        await using var comoB = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionB);

        Assert.Equal(0, await EjecutarAsync(comoB, "UPDATE tramites SET nombre = 'robado' WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        Assert.Equal(0, await EjecutarAsync(comoB, "DELETE FROM requisitos_tramite WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        Assert.Equal(0, await EjecutarAsync(comoB, "DELETE FROM pasos_ruta WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        var insercion = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            comoB, "INSERT INTO configuracion_tramites (institucion_id, plazo_subsanacion_dias, umbral_por_vencer_dias) VALUES (@a, 9, 0)", ("a", _escenario.InstitucionA)));
        Assert.Equal("42501", insercion.SqlState);
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM tramites WHERE institucion_id = '{_escenario.InstitucionA}'"));
    }

    [Fact]
    public async Task Sin_variable_o_con_contexto_de_plataforma_la_aplicacion_no_ve_ninguna_fila()
    {
        await using var sinContexto = await _escenario.AbrirComoAplicacionSinContextoAsync();
        await using var plataforma = await _escenario.AbrirComoAplicacionAsync("plataforma", null);

        foreach (var tabla in Tablas)
        {
            Assert.Equal(0, await EscalarAsync(sinContexto, $"SELECT count(*) FROM {tabla}"));
            Assert.Equal(0, await EscalarAsync(plataforma, $"SELECT count(*) FROM {tabla}"));
        }
    }

    [Fact]
    public async Task IgnoreQueryFilters_no_trae_filas_de_otra_institucion_porque_RLS_las_oculta()
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionB);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();

        var sinFiltro = await db.Set<Tramite>().IgnoreQueryFilters().ToListAsync(TestContext.Current.CancellationToken);
        var conFiltro = await db.Set<Tramite>().ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(_escenario.InstitucionB, Assert.Single(sinFiltro).InstitucionId);
        Assert.Single(conFiltro);
    }

    [Fact]
    public async Task Sin_institucion_fijada_consultar_tramites_falla_cerrado()
    {
        var ambito = _escenario.Ambito(_escenario.InstitucionA);
        await using (ambito)
        {
            // Se reemplaza el contexto por uno sin institución: la consulta debe lanzar y no devolver filas.
            var opciones = new DbContextOptionsBuilder<MesaPartesDbContext>()
                .UseNpgsql(postgres.CadenaDeConexionPara("ignorada", RolDeBaseDeDatos.Aplicacion)).Options;
            using var sinContexto = new MesaPartesDbContext(opciones, new MesaPartes.Api.Middleware.ContextoDeInstitucion(), new RelojSimulado());

            await Assert.ThrowsAsync<InvalidOperationException>(() => sinContexto.Set<Tramite>().CountAsync(TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task Un_tramite_no_puede_apuntar_a_un_area_de_otra_institucion_por_la_clave_foranea_compuesta()
    {
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            propietario,
            "INSERT INTO tramites (id, institucion_id, nombre, descripcion, costo, plazo_dias_habiles, area_id, activo, version) " +
            "VALUES (gen_random_uuid(), @b, 'Cruzado', 'x', 0, 1, @area, false, 1)",
            ("b", _escenario.InstitucionB), ("area", _areaA)));

        Assert.Equal("23503", error.SqlState); // violación de clave foránea
    }

    [Fact]
    public async Task El_nombre_unico_no_distingue_mayusculas_dentro_de_una_institucion_pero_si_se_repite_entre_instituciones()
    {
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();

        // «Constancia» ya existe en A y en B (la sembraron las dos instituciones): entre instituciones es válido.
        Assert.Equal(1, await EscalarAsync(propietario, "SELECT count(*) FROM tramites WHERE institucion_id = @a AND lower(nombre) = 'constancia'", ("a", _escenario.InstitucionA)));
        Assert.Equal(1, await EscalarAsync(propietario, "SELECT count(*) FROM tramites WHERE institucion_id = @b AND lower(nombre) = 'constancia'", ("b", _escenario.InstitucionB)));

        var repetido = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            propietario,
            "INSERT INTO tramites (id, institucion_id, nombre, descripcion, costo, plazo_dias_habiles, area_id, activo, version) " +
            "SELECT gen_random_uuid(), institucion_id, 'CONSTANCIA', 'x', 0, 1, area_id, false, 1 FROM tramites WHERE institucion_id = @a",
            ("a", _escenario.InstitucionA)));
        Assert.Equal("23505", repetido.SqlState); // violación de índice único
    }

    // ---------- ayudantes ----------

    /// <summary>Crea un administrador, un área, un horario, un trámite «Constancia» y la configuración de la institución.</summary>
    private async Task<Guid> SembrarInstitucionAsync(string subdominio, Guid? institucion, string dni, string correo)
    {
        var cuenta = await _escenario.CrearCuentaAsync(dni, correo, conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion, institucion: institucion);
        var cookie = await _escenario.SesionActivaAsync(cuenta);

        var area = await _escenario.PedirAsync(HttpMethod.Post, "/admin/areas", subdominio, new { nombre = "Secretaría", descripcion = "Atención" }, cookie);
        Assert.Equal(HttpStatusCode.Created, area.StatusCode);
        var areaId = (await EscenarioDeInvitaciones.JsonAsync(area)).GetProperty("id").GetGuid();

        var horario = await _escenario.PedirAsync(
            HttpMethod.Put, "/admin/horario", subdominio, new { tramos = new[] { new { diaSemana = 1, horaApertura = "08:00", horaCierre = "13:00" } } }, cookie);
        Assert.Equal(HttpStatusCode.OK, horario.StatusCode);

        var tramite = await _escenario.PedirAsync(HttpMethod.Post, "/admin/tramites", subdominio, new
        {
            nombre = "Constancia",
            descripcion = "Documento de prueba.",
            costo = "15.00",
            plazoDiasHabiles = 3,
            areaId,
            activo = true,
            requisitos = new[] { new { texto = "Partida de nacimiento", obligatorio = true, modalidad = "adjuntar", nombreDocumento = "Partida", condicion = "siempre" } },
            ruta = new[] { new { areaId, accion = "revisar_visto_bueno" } },
        }, cookie);
        Assert.Equal(HttpStatusCode.Created, tramite.StatusCode);

        var configuracion = await _escenario.PedirAsync(
            HttpMethod.Put, "/admin/configuracion-tramites", subdominio, new { plazoSubsanacionDias = 3, umbralPorVencerDias = 0 }, cookie);
        Assert.Equal(HttpStatusCode.OK, configuracion.StatusCode);
        return areaId;
    }

    private static async Task<long> EscalarAsync(NpgsqlConnection conexion, string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var comando = Crear(conexion, sql, parametros);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<int> EjecutarAsync(NpgsqlConnection conexion, string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var comando = Crear(conexion, sql, parametros);
        return await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static NpgsqlCommand Crear(NpgsqlConnection conexion, string sql, (string Nombre, object Valor)[] parametros)
    {
        var comando = new NpgsqlCommand(sql, conexion);
        foreach (var (nombre, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nombre, valor);
        }

        return comando;
    }
}
