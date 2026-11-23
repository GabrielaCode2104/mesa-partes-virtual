using System.Security.Cryptography;
using MesaPartes.Api.IntegrationTests.Aislamiento;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Application.Auditoria;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Auditoria;

/// <summary>
/// T048 (FR-036, R-12) con PostgreSQL real, la migración inicial y el rol de la API: la auditoría es de solo inserción
/// para <c>mpv_app</c>, la huella de origen es un HMAC y nunca la IP, las filas no guardan datos personales y cada ámbito
/// lee solo lo suyo (la plataforma, mediante una vista sin columnas protegidas). Fallan hasta que T049 cree la auditoría.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class AuditoriaTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string PermisoDenegado = "42501";
    private const string IpDePrueba = "203.0.113.77";

    private static readonly InterceptorDeConexion InterceptorCompartido = new();

    private readonly string _nombreBase = "t048_" + Guid.NewGuid().ToString("N")[..16];
    private readonly Guid _institucionA = Guid.CreateVersion7();
    private readonly Guid _institucionB = Guid.CreateVersion7();
    private readonly RelojSimulado _reloj = new();
    private readonly byte[] _claveDeHuella = RandomNumberGenerator.GetBytes(32);

    public async ValueTask InitializeAsync()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        await EsquemaInicial.PrepararAsync(postgres, _nombreBase, cancelacion);
        await postgres.EjecutarEnBaseAsync(
            _nombreBase,
            $"""
            INSERT INTO instituciones (id, nombre, tipo, subdominio, estado, color_institucional, creada_en, actualizada_en)
            VALUES ('{_institucionA}', 'Institución A', 'publica', 'auditoria-a', 'activa', '#1F3A5F', now(), now()),
                   ('{_institucionB}', 'Institución B', 'publica', 'auditoria-b', 'activa', '#1F3A5F', now(), now());
            """,
            cancelacion);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // ---------- inserción permitida ----------

    [Fact]
    public async Task La_aplicacion_puede_insertar_un_evento_de_auditoria_de_su_institucion()
    {
        var usuario = Guid.CreateVersion7();
        await RegistrarAsync(
            ContextoDe(_institucionA),
            new SolicitudDeAuditoria(CatalogoDeAcciones.PersonalAlta, ResultadoDeAuditoria.Exito)
            {
                ActorUsuarioId = null,
                ActorRol = "administrador_institucion",
                EntidadTipo = "usuario",
                EntidadId = usuario,
                Motivo = "alta de responsable de área",
                DireccionIp = IpDePrueba,
                CorrelacionId = "corr-001",
            });

        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Propietario);
        Assert.Equal(1, await EscalarAsync(
            conexion,
            $"SELECT count(*) FROM auditoria WHERE institucion_id = '{_institucionA}' AND accion = 'personal.alta' " +
            $"AND resultado = 'exito' AND entidad_tipo = 'usuario' AND entidad_id = '{usuario}' AND correlacion_id = 'corr-001' " +
            "AND actor_rol = 'administrador_institucion'"));
    }

    [Fact]
    public async Task Un_evento_de_plataforma_se_guarda_sin_institucion()
    {
        await RegistrarAsync(
            ContextoPlataforma(),
            new SolicitudDeAuditoria(CatalogoDeAcciones.InstitucionRegistrada, ResultadoDeAuditoria.Exito));

        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Propietario);
        Assert.Equal(1, await EscalarAsync(
            conexion, "SELECT count(*) FROM auditoria WHERE accion = 'institucion.registrada' AND institucion_id IS NULL"));
    }

    [Fact]
    public async Task La_fecha_del_evento_sale_del_reloj_y_el_identificador_es_un_UUID_v7()
    {
        _reloj.Fijar(new DateTimeOffset(2026, 12, 5, 8, 30, 0, TimeSpan.Zero));
        await RegistrarAsync(
            ContextoDe(_institucionA), new SolicitudDeAuditoria(CatalogoDeAcciones.SesionIniciada, ResultadoDeAuditoria.Exito));

        using var lectura = Abrir(ContextoDe(_institucionA));
        var evento = await lectura.Set<EventoDeAuditoria>().SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(_reloj.AhoraUtc, evento.OcurrioEn);
        Assert.Equal(7, evento.Id.Version);
    }

    [Fact]
    public async Task Una_accion_fuera_del_catalogo_se_rechaza_en_la_aplicacion_y_en_la_base()
    {
        Assert.Throws<ArgumentException>(() => new SolicitudDeAuditoria("usuario.borrado", ResultadoDeAuditoria.Exito));

        await using var conexion = await AbrirComoAsync("institucion", _institucionA);
        var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            conexion,
            $"INSERT INTO auditoria (id, institucion_id, ocurrio_en, accion, resultado) " +
            $"VALUES (gen_random_uuid(), '{_institucionA}', now(), 'usuario.borrado', 'exito')"));
        Assert.Equal("23514", error.SqlState);
    }

    // ---------- solo inserción ----------

    [Theory]
    [InlineData(RolDeBaseDeDatos.Aplicacion)]
    [InlineData(RolDeBaseDeDatos.Hangfire)]
    public async Task La_aplicacion_y_Hangfire_no_pueden_modificar_ni_borrar_eventos(RolDeBaseDeDatos rol)
    {
        await RegistrarAsync(
            ContextoDe(_institucionA), new SolicitudDeAuditoria(CatalogoDeAcciones.SesionCerrada, ResultadoDeAuditoria.Exito));
        await using var conexion = rol == RolDeBaseDeDatos.Aplicacion
            ? await AbrirComoAsync("institucion", _institucionA)
            : await AbrirAsync(rol);

        await AfirmarPermisoDenegadoAsync(conexion, "UPDATE auditoria SET resultado = 'fallo'");
        await AfirmarPermisoDenegadoAsync(conexion, "UPDATE auditoria SET motivo = 'alterado' WHERE institucion_id IS NOT NULL");
        await AfirmarPermisoDenegadoAsync(conexion, "DELETE FROM auditoria");
        await AfirmarPermisoDenegadoAsync(conexion, "TRUNCATE auditoria");
    }

    [Fact]
    public async Task Volver_a_aplicar_roles_sql_no_devuelve_a_la_API_el_permiso_de_modificar_la_auditoria()
    {
        await postgres.AplicarRolesAsync(_nombreBase, TestContext.Current.CancellationToken);
        await using var conexion = await AbrirComoAsync("institucion", _institucionA);

        await AfirmarPermisoDenegadoAsync(conexion, "UPDATE auditoria SET resultado = 'fallo'");
        await AfirmarPermisoDenegadoAsync(conexion, "DELETE FROM auditoria");
    }

    // ---------- huella de origen ----------

    [Fact]
    public void La_huella_de_origen_es_un_HMAC_de_la_IP_y_nunca_la_IP()
    {
        var huella = new HuellaDeOrigen(_claveDeHuella);
        var esperada = Convert.ToHexStringLower(HMACSHA256.HashData(_claveDeHuella, System.Text.Encoding.UTF8.GetBytes(IpDePrueba)))[..32];

        Assert.Equal(esperada, huella.Calcular(IpDePrueba));
        Assert.Equal(huella.Calcular(IpDePrueba), huella.Calcular(IpDePrueba)); // determinista: correlaciona intentos
        Assert.NotEqual(huella.Calcular(IpDePrueba), huella.Calcular("203.0.113.78"));
        Assert.NotEqual(huella.Calcular(IpDePrueba), new HuellaDeOrigen(RandomNumberGenerator.GetBytes(32)).Calcular(IpDePrueba));
        Assert.DoesNotContain(IpDePrueba, huella.Calcular(IpDePrueba), StringComparison.Ordinal);
    }

    [Fact]
    public void La_huella_no_se_puede_crear_con_una_clave_corta_ni_calcular_sin_IP()
    {
        Assert.Throws<ArgumentException>(() => new HuellaDeOrigen(new byte[8]));
        Assert.Throws<ArgumentException>(() => new HuellaDeOrigen(_claveDeHuella).Calcular(" "));
    }

    [Fact]
    public async Task La_fila_guarda_la_huella_y_en_ninguna_columna_aparece_la_IP()
    {
        await RegistrarAsync(
            ContextoDe(_institucionA),
            new SolicitudDeAuditoria(CatalogoDeAcciones.SesionFallida, ResultadoDeAuditoria.Fallo)
            {
                Motivo = "credenciales inválidas",
                DireccionIp = IpDePrueba,
            });

        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Propietario);
        var fila = await TextoDeLaFilaAsync(conexion);
        Assert.DoesNotContain(IpDePrueba, fila, StringComparison.Ordinal);
        var huella = (string)(await ValorAsync(conexion, "SELECT huella_origen FROM auditoria"))!;
        Assert.Equal(new HuellaDeOrigen(_claveDeHuella).Calcular(IpDePrueba), huella);
    }

    [Fact]
    public async Task Sin_IP_la_huella_queda_vacia()
    {
        await RegistrarAsync(
            ContextoDe(_institucionA), new SolicitudDeAuditoria(CatalogoDeAcciones.SesionCerrada, ResultadoDeAuditoria.Exito));

        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Propietario);
        Assert.Equal(DBNull.Value, await ValorAsync(conexion, "SELECT huella_origen FROM auditoria"));
    }

    // ---------- sin datos personales ----------

    [Fact]
    public async Task La_tabla_no_tiene_columnas_para_datos_personales()
    {
        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Propietario);

        Assert.Equal(0, await EscalarAsync(
            conexion,
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'auditoria' AND column_name IN " +
            "('dni', 'dni_idx', 'nombres', 'correo', 'correo_idx', 'celular', 'ip', 'direccion_ip', 'contrasena', 'codigo')"));
        // Las 12 columnas de data-model.md; dato_anterior_protegido está diferido (FR-046).
        Assert.Equal(12, await EscalarAsync(
            conexion, "SELECT count(*) FROM information_schema.columns WHERE table_name = 'auditoria'"));
    }

    [Fact]
    public async Task Las_columnas_de_auditoria_son_las_del_modelo_de_datos()
    {
        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Propietario);

        Assert.Equal(12, await EscalarAsync(
            conexion,
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'auditoria' AND column_name IN " +
            "('id', 'institucion_id', 'ocurrio_en', 'actor_usuario_id', 'actor_rol', 'accion', 'entidad_tipo', 'entidad_id', " +
            "'resultado', 'motivo', 'huella_origen', 'correlacion_id')"));
    }

    // ---------- lectura por institución con RLS ----------

    [Fact]
    public async Task Cada_institucion_lee_solo_su_auditoria_y_sin_contexto_no_se_lee_nada()
    {
        await RegistrarAsync(
            ContextoDe(_institucionA), new SolicitudDeAuditoria(CatalogoDeAcciones.AreaCreada, ResultadoDeAuditoria.Exito));
        await RegistrarAsync(
            ContextoDe(_institucionB), new SolicitudDeAuditoria(CatalogoDeAcciones.AreaEditada, ResultadoDeAuditoria.Exito));
        await RegistrarAsync(
            ContextoPlataforma(), new SolicitudDeAuditoria(CatalogoDeAcciones.InstitucionRegistrada, ResultadoDeAuditoria.Exito));

        using (var comoA = Abrir(ContextoDe(_institucionA)))
        {
            var visibles = await comoA.Set<EventoDeAuditoria>().ToListAsync(TestContext.Current.CancellationToken);
            Assert.Equal([CatalogoDeAcciones.AreaCreada], visibles.Select(e => e.Accion));
        }

        // SQL directo con el rol de la API: ni IgnoreQueryFilters ni una consulta propia saltan la política RLS.
        await using (var sqlComoB = await AbrirComoAsync("institucion", _institucionB))
        {
            Assert.Equal(1, await EscalarAsync(sqlComoB, "SELECT count(*) FROM auditoria"));
            Assert.Equal(0, await EscalarAsync(sqlComoB, $"SELECT count(*) FROM auditoria WHERE institucion_id = '{_institucionA}'"));
        }

        await using var sinContexto = await AbrirAsync(RolDeBaseDeDatos.Aplicacion);
        Assert.Equal(0, await EscalarAsync(sinContexto, "SELECT count(*) FROM auditoria"));
    }

    [Fact]
    public async Task Una_institucion_no_puede_insertar_eventos_de_otra_ni_de_plataforma()
    {
        await using var comoA = await AbrirComoAsync("institucion", _institucionA);

        var deOtra = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            comoA,
            $"INSERT INTO auditoria (id, institucion_id, ocurrio_en, accion, resultado) " +
            $"VALUES (gen_random_uuid(), '{_institucionB}', now(), 'area.creada', 'exito')"));
        Assert.Equal(PermisoDenegado, deOtra.SqlState);

        var dePlataforma = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            comoA,
            "INSERT INTO auditoria (id, institucion_id, ocurrio_en, accion, resultado) " +
            "VALUES (gen_random_uuid(), NULL, now(), 'area.creada', 'exito')"));
        Assert.Equal(PermisoDenegado, dePlataforma.SqlState);
    }

    [Fact]
    public async Task La_plataforma_lee_directo_solo_sus_eventos_y_los_de_institucion_solo_por_la_vista()
    {
        await RegistrarAsync(
            ContextoDe(_institucionA), new SolicitudDeAuditoria(CatalogoDeAcciones.AreaCreada, ResultadoDeAuditoria.Exito));
        await RegistrarAsync(
            ContextoDe(_institucionB), new SolicitudDeAuditoria(CatalogoDeAcciones.AreaEditada, ResultadoDeAuditoria.Exito));
        await RegistrarAsync(
            ContextoPlataforma(), new SolicitudDeAuditoria(CatalogoDeAcciones.InstitucionRegistrada, ResultadoDeAuditoria.Exito));

        await using (var comoPlataforma = await AbrirComoAsync("plataforma", null))
        {
            Assert.Equal(1, await EscalarAsync(comoPlataforma, "SELECT count(*) FROM auditoria"));
            Assert.Equal(3, await EscalarAsync(comoPlataforma, "SELECT count(*) FROM auditoria_plataforma"));
        }

        // La vista no es una puerta trasera: una institución o una solicitud sin contexto no ven nada por ella.
        await using (var comoInstitucion = await AbrirComoAsync("institucion", _institucionA))
        {
            Assert.Equal(0, await EscalarAsync(comoInstitucion, "SELECT count(*) FROM auditoria_plataforma"));
        }

        await using var sinContexto = await AbrirAsync(RolDeBaseDeDatos.Aplicacion);
        Assert.Equal(0, await EscalarAsync(sinContexto, "SELECT count(*) FROM auditoria_plataforma"));
    }

    [Fact]
    public async Task La_vista_de_plataforma_no_expone_columnas_protegidas_y_no_se_puede_escribir()
    {
        await using var conexion = await AbrirAsync(RolDeBaseDeDatos.Propietario);
        Assert.Equal(0, await EscalarAsync(
            conexion,
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'auditoria_plataforma' " +
            "AND column_name IN ('dato_anterior_protegido', 'huella_origen')"));

        await using var comoPlataforma = await AbrirComoAsync("plataforma", null);
        await AfirmarPermisoDenegadoAsync(comoPlataforma, "DELETE FROM auditoria_plataforma");
        await AfirmarPermisoDenegadoAsync(comoPlataforma, "UPDATE auditoria_plataforma SET resultado = 'fallo'");
    }

    // ---------- Apoyo ----------

    private ContextoDeInstitucion ContextoDe(Guid institucion)
    {
        var contexto = new ContextoDeInstitucion();
        contexto.FijarInstitucion(institucion);
        return contexto;
    }

    private static ContextoDeInstitucion ContextoPlataforma()
    {
        var contexto = new ContextoDeInstitucion();
        contexto.FijarPlataforma();
        return contexto;
    }

    private MesaPartesDbContext Abrir(ContextoDeInstitucion contexto)
    {
        var opciones = new DbContextOptionsBuilder<MesaPartesDbContext>()
            .UseNpgsql(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Aplicacion))
            .AddInterceptors(InterceptorCompartido)
            .Options;
        return new MesaPartesDbContext(opciones, contexto, _reloj);
    }

    private async Task RegistrarAsync(ContextoDeInstitucion contexto, SolicitudDeAuditoria solicitud)
    {
        using var db = Abrir(contexto);
        IRegistroDeAuditoria registro = new RegistroDeAuditoria(db, contexto, _reloj, new HuellaDeOrigen(_claveDeHuella));
        registro.Registrar(solicitud);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<NpgsqlConnection> AbrirAsync(RolDeBaseDeDatos rol)
    {
        var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(_nombreBase, rol));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        return conexion;
    }

    private async Task<NpgsqlConnection> AbrirComoAsync(string contexto, Guid? institucion)
    {
        var conexion = await AbrirAsync(RolDeBaseDeDatos.Aplicacion);
        await using var comando = new NpgsqlCommand(
            "SELECT set_config('app.contexto', @c, false), set_config('app.institucion_id', @i, false)", conexion);
        comando.Parameters.AddWithValue("c", contexto);
        comando.Parameters.AddWithValue("i", institucion?.ToString("D") ?? string.Empty);
        await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        return conexion;
    }

    private static async Task AfirmarPermisoDenegadoAsync(NpgsqlConnection conexion, string sql)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(conexion, sql));
        Assert.Equal(PermisoDenegado, error.SqlState);
    }

    private static async Task<int> EjecutarAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        return await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<long> EscalarAsync(NpgsqlConnection conexion, string sql)
        => (long)(await ValorAsync(conexion, sql))!;

    private static async Task<object?> ValorAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        return await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<string> TextoDeLaFilaAsync(NpgsqlConnection conexion)
        => (string)(await ValorAsync(conexion, "SELECT a::text FROM auditoria a LIMIT 1"))!;
}
