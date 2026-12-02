using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Presentacion;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Tramites;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Expedientes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Aislamiento;

/// <summary>
/// T243 (RNF-18, SC-207, FR-230, FR-269): aislamiento de <c>borradores_presentacion</c>, <c>expedientes</c>, <c>beneficiarios</c>,
/// <c>adjuntos</c>, <c>movimientos</c>, <c>contadores_expediente</c> y <c>constancias</c> con datos reales de dos instituciones:
/// SQL directo con el rol de la aplicación, variable ausente, <c>IgnoreQueryFilters</c> con RLS, tablas de solo inserción, datos
/// personales cifrados, claves foráneas compuestas y la restricción del adjunto. Fallan hasta que T251 cree las tablas.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class PresentacionAislamientoTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private static readonly string[] Tablas =
        ["borradores_presentacion", "expedientes", "beneficiarios", "adjuntos", "movimientos", "contadores_expediente", "constancias"];

    private static readonly DateTimeOffset Ahora = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);

    private EscenarioDeInvitaciones _escenario = null!;
    private Guid _expedienteA;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);
        var tramiteA = await SiembraDePresentacion.SembrarTramiteAsync(_escenario, ApoyoDeAcceso.SubdominioA, null, "60000001", "a@ejemplo.pe");
        var tramiteB = await SiembraDePresentacion.SembrarTramiteAsync(_escenario, ApoyoDeAcceso.SubdominioB, _escenario.InstitucionB, "60000002", "b@ejemplo.pe");
        var solicitanteA = await _escenario.CrearUsuarioAsync(_escenario.InstitucionA, "70000001", "solicitante.a@ejemplo.pe");
        var solicitanteB = await _escenario.CrearUsuarioAsync(_escenario.InstitucionB, "70000002", "solicitante.b@ejemplo.pe");
        _expedienteA = await SembrarAsync(_escenario.InstitucionA, tramiteA, solicitanteA, "70000001");
        await SembrarAsync(_escenario.InstitucionB, tramiteB, solicitanteB, "70000002");
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task Con_la_variable_de_una_institucion_el_SQL_directo_solo_ve_sus_filas_en_las_siete_tablas()
    {
        await using var comoB = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionB);

        foreach (var tabla in Tablas)
        {
            Assert.True(await EscalarAsync(comoB, $"SELECT count(*) FROM {tabla}") == 1, $"{tabla} debería mostrar solo la fila de B");
            Assert.Equal(0, await EscalarAsync(comoB, $"SELECT count(*) FROM {tabla} WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        }
    }

    [Fact]
    public async Task Modificar_o_borrar_filas_de_otra_institucion_no_afecta_a_ninguna_y_insertar_una_viola_la_politica()
    {
        await using var comoB = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionB);

        Assert.Equal(0, await EjecutarAsync(comoB, "UPDATE expedientes SET estado = 'archivado' WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        Assert.Equal(0, await EjecutarAsync(comoB, "DELETE FROM borradores_presentacion WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        Assert.Equal(0, await EjecutarAsync(comoB, "DELETE FROM adjuntos WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        Assert.Equal(0, await EjecutarAsync(comoB, "UPDATE contadores_expediente SET ultimo = 0 WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        var insercion = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            comoB, "INSERT INTO contadores_expediente (institucion_id, anio, ultimo) VALUES (@a, 2030, 7)", ("a", _escenario.InstitucionA)));
        Assert.Equal("42501", insercion.SqlState);
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT ultimo FROM contadores_expediente WHERE institucion_id = '{_escenario.InstitucionA}' AND anio = 2026"));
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
    public async Task IgnoreQueryFilters_no_trae_expedientes_ni_beneficiarios_de_otra_institucion_porque_RLS_los_oculta()
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionB);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var cancelacion = TestContext.Current.CancellationToken;

        var expedientes = await db.Set<Expediente>().IgnoreQueryFilters().ToListAsync(cancelacion);
        var beneficiarios = await db.Set<BeneficiarioDeExpediente>().IgnoreQueryFilters().ToListAsync(cancelacion);

        Assert.Equal(_escenario.InstitucionB, Assert.Single(expedientes).InstitucionId);
        Assert.Equal(_escenario.InstitucionB, Assert.Single(beneficiarios).InstitucionId);
    }

    [Theory]
    [InlineData("UPDATE movimientos SET comentario = NULL")]
    [InlineData("DELETE FROM movimientos")]
    [InlineData("UPDATE constancias SET codigo = 'AAAAAAAAAAAA'")]
    [InlineData("DELETE FROM constancias")]
    public async Task Los_movimientos_y_las_constancias_son_de_solo_insercion_aun_en_la_propia_institucion(string sql)
    {
        await using var comoA = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionA);

        var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(comoA, sql));

        Assert.Equal("42501", error.SqlState); // permiso denegado
    }

    [Fact]
    public async Task Los_datos_personales_se_guardan_cifrados_y_se_leen_en_claro_con_la_aplicacion()
    {
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();

        Assert.Equal(0, await EscalarAsync(propietario, "SELECT count(*) FROM beneficiarios WHERE position(convert_to('Luis', 'UTF8') in nombres) > 0"));
        Assert.Equal(0, await EscalarAsync(propietario, "SELECT count(*) FROM beneficiarios WHERE position(convert_to('7123', 'UTF8') in dni) > 0"));
        Assert.Equal(0, await EscalarAsync(propietario, "SELECT count(*) FROM borradores_presentacion WHERE position(convert_to('Luis', 'UTF8') in beneficiario_nombres) > 0"));
        Assert.Equal(0, await EscalarAsync(propietario, "SELECT count(*) FROM adjuntos WHERE position(convert_to('Carta', 'UTF8') in nombre_original) > 0"));
        Assert.Equal(0, await EscalarAsync(propietario, "SELECT count(*) FROM beneficiarios WHERE dni_idx LIKE '7123%'"));

        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var beneficiario = await db.Set<BeneficiarioDeExpediente>().SingleAsync(TestContext.Current.CancellationToken);
        var adjunto = await db.Set<Adjunto>().SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal("Luis Quispe Ramos", beneficiario.NombresEnClaro);
        Assert.Equal("71234561", beneficiario.DniEnClaro);
        Assert.Equal("Carta poder de Luis.pdf", adjunto.NombreOriginalEnClaro);
    }

    [Fact]
    public async Task Una_constancia_no_puede_apuntar_a_un_expediente_de_otra_institucion_por_la_clave_foranea_compuesta()
    {
        // Constancia y no beneficiario: el expediente de A ya tiene su beneficiario y el índice único saltaría antes que la clave.
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            propietario,
            "INSERT INTO constancias (id, institucion_id, expediente_id, tipo, codigo, contenido_hash, emitida_en) " +
            "VALUES (gen_random_uuid(), @b, @expediente, 'presentacion', 'ZZZZZZZZZZZZ', repeat('0', 64), now())",
            ("b", _escenario.InstitucionB), ("expediente", _expedienteA)));

        Assert.Equal("23503", error.SqlState); // violación de clave foránea
        Assert.Equal("fk_constancias_expediente_institucion", error.ConstraintName);
    }

    [Fact]
    public async Task Un_adjunto_pertenece_a_un_borrador_o_a_un_expediente_y_nunca_a_ninguno_ni_a_los_dos()
    {
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();
        const string Insertar =
            "INSERT INTO adjuntos (id, institucion_id, borrador_id, expediente_id, rol, nombre_original, tipo_contenido, tamano_bytes, sha256, clave_objeto, subido_en) " +
            "SELECT gen_random_uuid(), institucion_id, {0}, {1}, 'requisito', '\\x00', 'pdf', 10, repeat('0', 64), 'x', now() FROM expedientes WHERE id = @expediente";

        var ninguno = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            propietario, string.Format(System.Globalization.CultureInfo.InvariantCulture, Insertar, "NULL", "NULL"), ("expediente", _expedienteA)));

        var losDos = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            propietario,
            string.Format(System.Globalization.CultureInfo.InvariantCulture, Insertar,
                "(SELECT b.id FROM borradores_presentacion b WHERE b.institucion_id = expedientes.institucion_id)", "id"),
            ("expediente", _expedienteA)));

        Assert.Equal("23514", ninguno.SqlState); // violación de la restricción CHECK
        Assert.Equal("23514", losDos.SqlState);
    }

    // ---------- ayudantes ----------

    /// <summary>Presenta un expediente con su beneficiario y su constancia, y deja un borrador con un adjunto.</summary>
    private async Task<Guid> SembrarAsync(Guid institucion, Guid tramiteId, Guid solicitante, string dniDelSolicitante)
    {
        var cancelacion = TestContext.Current.CancellationToken;
        await using var ambito = _escenario.Ambito(institucion);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var contador = ActivatorUtilities.CreateInstance<ContadorDeExpedientes>(ambito.ServiceProvider);
        var tramite = await db.Set<Tramite>().Include(t => t.Requisitos).Include(t => t.Ruta).AsNoTracking().SingleAsync(t => t.Id == tramiteId, cancelacion);
        var estudiante = Beneficiario.EnRepresentacion(
            "Luis Quispe Ramos", "71234561", SituacionDelBeneficiario.Estudiante, "3.º de secundaria", null, RelacionConElBeneficiario.Apoderado,
            dniDelSolicitante, 2026).Valor;

        await using var transaccion = await db.Database.BeginTransactionAsync(cancelacion);
        var numero = await contador.SiguienteAsync(Ahora, cancelacion);
        var presentado = Expediente.Presentar(
            institucion, numero, TramiteCongelado.Desde(tramite), solicitante, Guid.NewGuid(), Ahora, HorarioDeAtencion.Crear([]).Valor, new HashSet<DateOnly>()).Valor;
        var expediente = presentado.Expediente;
        var contenido = new ContenidoDeConstancia(
            TipoDeConstancia.Presentacion, numero, Ahora, institucion, tramite.Nombre, null, CodigoDeVerificacion.Generar());
        var borrador = BorradorDePresentacion.Crear(institucion, tramiteId, solicitante, estudiante, Ahora);
        var documento = ReglasDeDocumentos.Validar("%PDF-1.7 carta poder"u8).Valor;

        db.Add(expediente);
        db.Add(presentado.Movimiento);
        db.Add(BeneficiarioDeExpediente.Registrar(institucion, expediente.Id, estudiante));
        db.Add(Constancia.Emitir(institucion, expediente.Id, contenido, null));
        db.Add(borrador);
        db.Add(Adjunto.DeBorrador(institucion, borrador.Id, tramite.Requisitos[0].Id, "Carta poder de Luis.pdf", documento, Ahora));
        await db.SaveChangesAsync(cancelacion);
        await transaccion.CommitAsync(cancelacion);
        return expediente.Id;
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
