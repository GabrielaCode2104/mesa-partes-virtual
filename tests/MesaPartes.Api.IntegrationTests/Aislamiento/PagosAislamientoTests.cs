using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Presentacion;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Pagos;
using MesaPartes.Domain.Tramites;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Expedientes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Aislamiento;

/// <summary>
/// T263, parte de aislamiento (RNF-18, RNF-19, SC-207, FR-221, FR-223; data-model.md <c>pagos.*</c>, <c>eventos_pago.*</c>,
/// <c>credenciales_pago.*</c>): con datos reales de dos instituciones, SQL directo con el rol de la aplicación, variable ausente,
/// <c>IgnoreQueryFilters</c> con RLS, <c>eventos_pago</c> de solo inserción con su clave única, credenciales cifradas y orden única
/// por institución. Fallan hasta que T272 cree las tablas.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class PagosAislamientoTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private static readonly string[] Tablas = ["pagos", "eventos_pago", "credenciales_pago"];
    private static readonly DateTimeOffset Ahora = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);
    private const string TokenDeA = "APP_USR-token-secreto-de-a-7f3e";
    private const string SecretoDeA = "firma-secreta-de-a";

    private EscenarioDeInvitaciones _escenario = null!;
    private Guid _pagoA;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);
        var tramiteA = await SiembraDePresentacion.SembrarTramiteAsync(_escenario, ApoyoDeAcceso.SubdominioA, null, "60000001", "a@ejemplo.pe");
        var tramiteB = await SiembraDePresentacion.SembrarTramiteAsync(_escenario, ApoyoDeAcceso.SubdominioB, _escenario.InstitucionB, "60000002", "b@ejemplo.pe");
        var solicitanteA = await _escenario.CrearUsuarioAsync(_escenario.InstitucionA, "70000001", "solicitante.a@ejemplo.pe");
        var solicitanteB = await _escenario.CrearUsuarioAsync(_escenario.InstitucionB, "70000002", "solicitante.b@ejemplo.pe");
        _pagoA = await SembrarAsync(_escenario.InstitucionA, tramiteA, solicitanteA, "ORD-A", TokenDeA, SecretoDeA);
        await SembrarAsync(_escenario.InstitucionB, tramiteB, solicitanteB, "ORD-B", "APP_USR-token-secreto-de-b-1c2d", "firma-secreta-de-b");
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task Con_la_variable_de_una_institucion_el_SQL_directo_solo_ve_sus_filas_en_las_tres_tablas()
    {
        await using var comoB = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionB);

        foreach (var tabla in Tablas)
        {
            Assert.True(await EscalarAsync(comoB, $"SELECT count(*) FROM {tabla}") == 1, $"{tabla} debería mostrar solo la fila de B");
            Assert.Equal(0, await EscalarAsync(comoB, $"SELECT count(*) FROM {tabla} WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        }
    }

    [Fact]
    public async Task Modificar_o_borrar_filas_de_otra_institucion_no_afecta_a_ninguna()
    {
        await using var comoB = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionB);

        Assert.Equal(0, await EjecutarAsync(comoB, "UPDATE pagos SET estado = 'aprobado' WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        Assert.Equal(0, await EjecutarAsync(comoB, "UPDATE credenciales_pago SET modo = 'produccion' WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        Assert.Equal(0, await EjecutarAsync(comoB, "DELETE FROM credenciales_pago WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM pagos WHERE institucion_id = '{_escenario.InstitucionA}' AND estado = 'pendiente'"));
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
    public async Task IgnoreQueryFilters_no_trae_pagos_ni_credenciales_de_otra_institucion_porque_RLS_los_oculta()
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionB);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var cancelacion = TestContext.Current.CancellationToken;

        Assert.Equal(_escenario.InstitucionB, Assert.Single(await db.Set<Pago>().IgnoreQueryFilters().ToListAsync(cancelacion)).InstitucionId);
        Assert.Equal(_escenario.InstitucionB, Assert.Single(await db.Set<EventoDePago>().IgnoreQueryFilters().ToListAsync(cancelacion)).InstitucionId);
        Assert.Equal(_escenario.InstitucionB, Assert.Single(await db.Set<CredencialesDePago>().IgnoreQueryFilters().ToListAsync(cancelacion)).InstitucionId);
    }

    [Theory]
    [InlineData("UPDATE eventos_pago SET resultado = 'ignorado'")]
    [InlineData("DELETE FROM eventos_pago")]
    public async Task Los_eventos_de_pago_son_de_solo_insercion_aun_en_la_propia_institucion(string sql)
    {
        await using var comoA = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionA);

        var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(comoA, sql));

        Assert.Equal("42501", error.SqlState); // permiso denegado
    }

    [Fact]
    public async Task El_mismo_evento_no_se_guarda_dos_veces_y_la_insercion_con_on_conflict_no_inserta_nada()
    {
        await using var comoA = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionA);
        const string Insertar =
            "INSERT INTO eventos_pago (id, institucion_id, orden_id, x_request_id, resultado, recibido_en) " +
            "VALUES (gen_random_uuid(), @a, 'ORD-A', 'req-1', 'duplicado', now())";

        var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(comoA, Insertar, ("a", _escenario.InstitucionA)));
        var insertadas = await EjecutarAsync(comoA, Insertar + " ON CONFLICT (institucion_id, orden_id, x_request_id) DO NOTHING", ("a", _escenario.InstitucionA));

        Assert.Equal("23505", error.SqlState); // violación de unicidad
        Assert.Equal(0, insertadas);
    }

    [Fact]
    public async Task La_orden_es_unica_por_institucion()
    {
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            propietario,
            "INSERT INTO pagos (id, institucion_id, expediente_id, monto, moneda, estado, modo, referencia, orden_id, requiere_revision, requiere_reembolso, creado_en) " +
            "SELECT gen_random_uuid(), institucion_id, expediente_id, monto, moneda, 'pendiente', modo, 'p' || replace(gen_random_uuid()::text, '-', ''), orden_id, false, false, now() " +
            "FROM pagos WHERE id = @pago",
            ("pago", _pagoA)));

        Assert.Equal("23505", error.SqlState);
    }

    [Fact]
    public async Task Un_pago_no_puede_apuntar_a_un_expediente_de_otra_institucion_por_la_clave_foranea_compuesta()
    {
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            propietario,
            "INSERT INTO pagos (id, institucion_id, expediente_id, monto, moneda, estado, modo, referencia, requiere_revision, requiere_reembolso, creado_en) " +
            "SELECT gen_random_uuid(), @b, expediente_id, monto, moneda, 'pendiente', modo, 'p' || replace(gen_random_uuid()::text, '-', ''), false, false, now() " +
            "FROM pagos WHERE id = @pago",
            ("b", _escenario.InstitucionB), ("pago", _pagoA)));

        Assert.Equal("23503", error.SqlState);
        Assert.Equal("fk_pagos_expediente_institucion", error.ConstraintName);
    }

    [Fact]
    public async Task Las_credenciales_se_guardan_cifradas_y_se_leen_en_claro_con_la_aplicacion()
    {
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();

        Assert.Equal(0, await EscalarAsync(propietario, "SELECT count(*) FROM credenciales_pago WHERE position(convert_to('APP_USR', 'UTF8') in access_token) > 0"));
        Assert.Equal(0, await EscalarAsync(propietario, "SELECT count(*) FROM credenciales_pago WHERE position(convert_to('firma-secreta', 'UTF8') in webhook_secret) > 0"));
        Assert.Equal(1, await EscalarAsync(propietario, "SELECT count(*) FROM credenciales_pago WHERE token_fin = '7f3e'"));

        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var credenciales = await db.Set<CredencialesDePago>().SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(TokenDeA, credenciales.AccessTokenEnClaro);
        Assert.Equal(SecretoDeA, credenciales.WebhookSecretEnClaro);
    }

    [Fact]
    public async Task Una_institucion_tiene_a_lo_sumo_una_fila_de_credenciales()
    {
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            propietario,
            "INSERT INTO credenciales_pago (id, institucion_id, modo, access_token, webhook_secret, token_fin, verificado_en, actualizado_por, actualizado_en) " +
            "SELECT gen_random_uuid(), institucion_id, modo, access_token, webhook_secret, token_fin, now(), actualizado_por, now() FROM credenciales_pago WHERE institucion_id = @a",
            ("a", _escenario.InstitucionA)));

        Assert.Equal("23505", error.SqlState);
    }

    // ---------- ayudantes ----------

    /// <summary>Presenta un expediente con costo y guarda un pago con su orden, un evento y las credenciales de la institución.</summary>
    private async Task<Guid> SembrarAsync(Guid institucion, Guid tramiteId, Guid solicitante, string ordenId, string token, string secreto)
    {
        var cancelacion = TestContext.Current.CancellationToken;
        await using var ambito = _escenario.Ambito(institucion);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var contador = ActivatorUtilities.CreateInstance<ContadorDeExpedientes>(ambito.ServiceProvider);
        var tramite = await db.Set<Tramite>().Include(t => t.Requisitos).Include(t => t.Ruta).AsNoTracking().SingleAsync(t => t.Id == tramiteId, cancelacion);

        await using var transaccion = await db.Database.BeginTransactionAsync(cancelacion);
        var numero = await contador.SiguienteAsync(Ahora, cancelacion);
        var presentado = Expediente.Presentar(
            institucion, numero, TramiteCongelado.Desde(tramite), solicitante, Guid.NewGuid(), Ahora, HorarioDeAtencion.Crear([]).Valor, new HashSet<DateOnly>()).Valor;
        var pago = Pago.Iniciar(presentado.Expediente, ModoDePago.Simulado, Ahora).Valor;
        pago.AsignarOrden(ordenId);

        db.Add(presentado.Expediente);
        db.Add(presentado.Movimiento);
        db.Add(pago);
        db.Add(EventoDePago.Registrar(institucion, ordenId, "req-1", ResultadoDeEventoDePago.Ignorado, Ahora));
        db.Add(CredencialesDePago.Crear(institucion, ModoDePago.Prueba, token, secreto, Guid.NewGuid(), Ahora).Valor);
        await db.SaveChangesAsync(cancelacion);
        await transaccion.CommitAsync(cancelacion);
        return pago.Id;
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
