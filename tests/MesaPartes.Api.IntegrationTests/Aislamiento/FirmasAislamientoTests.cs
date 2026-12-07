using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Gestion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Gestion;
using MesaPartes.Domain.Firmas;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Aislamiento;

/// <summary>
/// T298 (bloque A de la enmienda 23; FR-246, RNF-18, SC-207): <c>firmas</c> con datos de dos instituciones, como las tablas de
/// T283 y T407. En cada institución el expediente llega a «para aprobación» por la API y su director lo resuelve con el caso de uso
/// de Application (el endpoint llega con T304): en A aprueba y en B deniega con motivo. La tabla es de solo inserción, cada firma
/// apunta al documento de respuesta de su propio expediente en su propia institución y el motivo se guarda cifrado.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class FirmasAislamientoTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string MotivoDeB = "Las notas de 5.º de primaria no están regularizadas.";

    private EscenarioDeInvitaciones _escenario = null!;
    private SiembraDeGestion _a = null!;
    private Guid _expedienteDeA;
    private Guid _expedienteDeB;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, c =>
        {
            EscenarioDeInvitaciones.SubirLimites(c);
            c["Documentos:Almacen"] = "Memoria";
        });
        _a = await SiembraDeGestion.CrearAsync(_escenario, _escenario.InstitucionA, "70");
        var b = await SiembraDeGestion.CrearAsync(_escenario, _escenario.InstitucionB, "80");
        _expedienteDeA = await ResolverAsync(_a, "70", ResultadoDeFirma.Aprobado, null);
        _expedienteDeB = await ResolverAsync(b, "80", ResultadoDeFirma.Denegado, MotivoDeB);
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    /// <summary>Presenta, lleva a aprobación y el director de la institución resuelve; exige éxito.</summary>
    private async Task<Guid> ResolverAsync(SiembraDeGestion siembra, string prefijo, string resultado, string? motivo)
    {
        var director = await _escenario.CrearCuentaAsync($"{prefijo}000004", $"director{prefijo}@ejemplo.pe", conSegundoFactor: true,
            rolDePersonal: Roles.Director, institucion: siembra.Institucion);
        var expediente = await siembra.PresentarAsync();
        var version = await siembra.ParaAprobacionAsync(expediente);

        await using var ambito = _escenario.Ambito(siembra.Institucion);
        var gestion = ambito.ServiceProvider.GetRequiredService<IGestion>();
        var resuelto = await gestion.ResolverAsync(director.Id, Roles.Director, expediente, new EntradaResolver(version, resultado, motivo), Ct);
        Assert.True(resuelto.EsExito, resuelto.Error?.Codigo);
        return expediente;
    }

    // ---------- la tabla ----------

    [Fact]
    public async Task Con_la_variable_de_una_institucion_el_SQL_directo_solo_ve_sus_firmas()
    {
        await using var comoB = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionB);

        Assert.Equal(1, await EscalarAsync(comoB, "SELECT count(*) FROM firmas"));
        Assert.Equal(0, await EscalarAsync(comoB, "SELECT count(*) FROM firmas WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
    }

    [Fact]
    public async Task Sin_variable_o_con_contexto_de_plataforma_la_aplicacion_no_ve_ninguna_firma()
    {
        await using var sinContexto = await _escenario.AbrirComoAplicacionSinContextoAsync();
        await using var plataforma = await _escenario.AbrirComoAplicacionAsync("plataforma", null);

        Assert.Equal(0, await EscalarAsync(sinContexto, "SELECT count(*) FROM firmas"));
        Assert.Equal(0, await EscalarAsync(plataforma, "SELECT count(*) FROM firmas"));
    }

    [Theory]
    [InlineData("UPDATE firmas SET resultado = 'denegado'")]
    [InlineData("UPDATE firmas SET sha256 = repeat('0', 64)")]
    [InlineData("DELETE FROM firmas")]
    public async Task Las_firmas_son_de_solo_insercion_aun_en_la_propia_institucion(string sql)
    {
        await using var comoA = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionA);

        var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(comoA, sql));

        Assert.Equal("42501", error.SqlState); // permiso denegado
    }

    [Fact]
    public async Task IgnoreQueryFilters_no_trae_firmas_de_otra_institucion_porque_RLS_las_oculta()
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionB);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();

        var firmas = await db.Set<Firma>().IgnoreQueryFilters().ToListAsync(Ct);

        var firma = Assert.Single(firmas);
        Assert.Equal(_escenario.InstitucionB, firma.InstitucionId);
        Assert.Equal(_expedienteDeB, firma.ExpedienteId);
    }

    [Fact]
    public async Task Una_firma_no_puede_apuntar_al_expediente_o_al_documento_de_otra_institucion()
    {
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => CopiarDeAAsync(propietario,
            "jsonb_build_object('id', gen_random_uuid(), 'institucion_id', @b)"));

        Assert.Equal("23503", error.SqlState); // violación de clave foránea
    }

    [Fact]
    public async Task Una_firma_solo_apunta_al_documento_de_respuesta_de_su_propio_expediente()
    {
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();
        var otroExpediente = await _a.PresentarAsync();

        var solicitud = await Assert.ThrowsAsync<PostgresException>(() => CopiarDeAAsync(propietario,
            "jsonb_build_object('id', gen_random_uuid(), 'adjunto_id', " +
            "(SELECT a.id FROM adjuntos a WHERE a.expediente_id = @e AND a.rol <> 'respuesta' LIMIT 1))",
            ("e", _expedienteDeA)));
        var deOtroExpediente = await Assert.ThrowsAsync<PostgresException>(() => CopiarDeAAsync(propietario,
            "jsonb_build_object('id', gen_random_uuid(), 'expediente_id', @e)", ("e", otroExpediente)));

        Assert.Equal("23503", solicitud.SqlState);
        Assert.Equal("23503", deOtroExpediente.SqlState);
    }

    [Theory]
    [InlineData("jsonb_build_object('id', gen_random_uuid(), 'resultado', 'observado')")]
    [InlineData("jsonb_build_object('id', gen_random_uuid(), 'resultado', 'denegado', 'motivo_cifrado', NULL)")]
    [InlineData("jsonb_build_object('id', gen_random_uuid(), 'sha256', 'abc')")]
    public async Task El_resultado_el_motivo_y_la_huella_tienen_su_restriccion(string cambios)
    {
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => CopiarDeAAsync(propietario, cambios));

        Assert.Equal("23514", error.SqlState); // violación de CHECK
    }

    [Fact]
    public async Task Aprobar_con_un_motivo_viola_la_restriccion_del_motivo()
    {
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => CopiarDeAAsync(propietario,
            "jsonb_build_object('id', gen_random_uuid(), 'motivo_cifrado', " +
            "(SELECT f.motivo_cifrado FROM firmas f WHERE f.institucion_id = @b))"));

        Assert.Equal("23514", error.SqlState);
    }

    // ---------- lo que guarda resolver y lo que lee el repositorio ----------

    [Fact]
    public async Task Resolver_guarda_una_firma_por_expediente_con_la_huella_del_documento_y_el_motivo_cifrado()
    {
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM firmas f JOIN adjuntos a ON a.id = f.adjunto_id WHERE f.expediente_id = '{_expedienteDeA}' " +
            "AND f.resultado = 'aprobado' AND f.motivo_cifrado IS NULL AND a.rol = 'respuesta' AND f.sha256 = a.sha256"));
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM firmas WHERE expediente_id = '{_expedienteDeB}' AND resultado = 'denegado' " +
            $"AND motivo_cifrado IS NOT NULL AND position(convert_to('{MotivoDeB}', 'UTF8') IN motivo_cifrado) = 0"));
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM expedientes WHERE id = '{_expedienteDeA}' AND estado = 'resuelto'"));
    }

    [Fact]
    public async Task El_repositorio_lee_la_firma_vigente_con_el_motivo_descifrado_y_el_documento_vigente()
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionB);
        var repositorio = ambito.ServiceProvider.GetRequiredService<IRepositorioDeGestion>();

        var vigente = await repositorio.FirmaVigenteAsync(_expedienteDeB, Ct);
        var documento = await repositorio.DocumentoDeRespuestaVigenteAsync(_expedienteDeB, Ct);

        Assert.NotNull(vigente);
        Assert.Equal(MotivoDeB, vigente.Firma.Motivo);
        Assert.False(string.IsNullOrWhiteSpace(vigente.Firmante));
        Assert.Equal(documento!.Id, vigente.Documento.Id);
        Assert.Equal(documento.Sha256, vigente.Firma.Sha256);
        Assert.Null(await repositorio.FirmaVigenteAsync(_expedienteDeA, Ct)); // la de A no existe para B
        Assert.Null(await repositorio.DocumentoDeRespuestaVigenteAsync(_expedienteDeA, Ct));
    }

    // ---------- ayudantes ----------

    /// <summary>Inserta una copia de la firma de A con los cambios indicados (un <c>jsonb</c> que se mezcla con la fila).</summary>
    private Task<int> CopiarDeAAsync(NpgsqlConnection propietario, string cambios, params (string Nombre, object Valor)[] mas)
        => EjecutarAsync(
            propietario,
            "INSERT INTO firmas SELECT * FROM jsonb_populate_record(NULL::firmas, " +
            $"(SELECT to_jsonb(f) || {cambios} FROM firmas f WHERE f.institucion_id = @a))",
            [("a", _escenario.InstitucionA), ("b", _escenario.InstitucionB), .. mas]);

    private static async Task<long> EscalarAsync(NpgsqlConnection conexion, string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var comando = Crear(conexion, sql, parametros);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(Ct), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<int> EjecutarAsync(NpgsqlConnection conexion, string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var comando = Crear(conexion, sql, parametros);
        return await comando.ExecuteNonQueryAsync(Ct);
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
