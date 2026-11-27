using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Verificacion;
using MesaPartes.Infrastructure.Identidad;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

/// <summary>
/// T036 con PostgreSQL real: tablas <c>sesiones</c>, <c>codigos_verificacion</c> y <c>mensajes_salientes</c>, sus
/// restricciones y su filtro global (institución opcional para sesiones y mensajes).
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class SesionesCodigosYMensajesConfiguracionTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private readonly string _nombreBase = "t036_" + Guid.NewGuid().ToString("N");
    private readonly RelojSimulado _reloj = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

    public async ValueTask InitializeAsync()
    {
        await postgres.EjecutarScriptAsync($"CREATE DATABASE {_nombreBase};", TestContext.Current.CancellationToken);
        using var contexto = Abrir(Plataforma());
        await contexto.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // ---------- sesiones ----------

    [Fact]
    public async Task Las_columnas_de_sesiones_siguen_el_modelo_de_datos()
    {
        Assert.Equal(10, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'sesiones' AND column_name IN " +
            "('id', 'institucion_id', 'usuario_id', 'estado', 'creada_en', 'ultimo_uso', 'expira_inactividad', " +
            "'expira_absoluta', 'revocada_en', 'motivo_revocacion')"));
    }

    [Fact]
    public async Task Una_sesion_de_institucion_y_una_de_plataforma_se_guardan_y_cada_ambito_ve_solo_las_suyas()
    {
        var institucion = await CrearInstitucionAsync("sesiones-uno");
        var usuario = await CrearUsuarioAsync(institucion, "dni-ses-1");
        var superadmin = await CrearUsuarioAsync(null, "dni-ses-super");
        var deInstitucion = NuevaSesion(institucion, usuario);
        var dePlataforma = NuevaSesion(null, superadmin);
        await GuardarAsync(deInstitucion);
        await GuardarAsync(dePlataforma);

        using (var lectura = Abrir(DeInstitucion(institucion)))
        {
            var visibles = await lectura.Set<Sesion>().ToListAsync(TestContext.Current.CancellationToken);
            Assert.Contains(visibles, s => s.Id == deInstitucion.Id);
            Assert.DoesNotContain(visibles, s => s.Id == dePlataforma.Id);
        }

        using (var lectura = Abrir(Plataforma()))
        {
            var visibles = await lectura.Set<Sesion>().ToListAsync(TestContext.Current.CancellationToken);
            Assert.Contains(visibles, s => s.Id == dePlataforma.Id);
            Assert.DoesNotContain(visibles, s => s.Id == deInstitucion.Id);
        }
    }

    [Fact]
    public async Task La_base_rechaza_estados_invalidos_y_revocaciones_incoherentes()
    {
        var institucion = await CrearInstitucionAsync("sesiones-dos");
        var usuario = await CrearUsuarioAsync(institucion, "dni-ses-2");

        var estadoInvalido = NuevaSesion(institucion, usuario);
        estadoInvalido.Estado = "otro";
        Assert.Equal("ck_sesiones_estado", await RestriccionQueFallaAsync(estadoInvalido));

        var revocadaSinFecha = NuevaSesion(institucion, usuario);
        revocadaSinFecha.Estado = Sesion.EstadoRevocada;
        Assert.Equal("ck_sesiones_revocada", await RestriccionQueFallaAsync(revocadaSinFecha));

        var fechaSinRevocar = NuevaSesion(institucion, usuario);
        fechaSinRevocar.RevocadaEn = _reloj.AhoraUtc;
        Assert.Equal("ck_sesiones_revocada", await RestriccionQueFallaAsync(fechaSinRevocar));

        var vigenciaInvertida = NuevaSesion(institucion, usuario);
        vigenciaInvertida.ExpiraAbsoluta = _reloj.AhoraUtc.AddMinutes(-1);
        Assert.Equal("ck_sesiones_vigencias", await RestriccionQueFallaAsync(vigenciaInvertida));

        var sinUsuario = await ErrorDeBaseAsync(NuevaSesion(institucion, Guid.NewGuid()));
        Assert.Equal("23503", sinUsuario.SqlState);
    }

    [Fact]
    public async Task Una_sesion_revocada_con_su_instante_es_valida()
    {
        var institucion = await CrearInstitucionAsync("sesiones-tres");
        var usuario = await CrearUsuarioAsync(institucion, "dni-ses-3");
        var sesion = NuevaSesion(institucion, usuario);
        sesion.Estado = Sesion.EstadoRevocada;
        sesion.RevocadaEn = _reloj.AhoraUtc;
        sesion.MotivoRevocacion = "contrasena_cambiada";

        await GuardarAsync(sesion);
    }

    // ---------- codigos_verificacion ----------

    [Fact]
    public async Task Las_columnas_de_codigos_de_verificacion_siguen_el_modelo_de_datos()
    {
        Assert.Equal(11, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'codigos_verificacion' AND column_name IN " +
            "('id', 'institucion_id', 'usuario_id', 'registro_pendiente_id', 'invitacion_id', 'canal', 'proposito', " +
            "'codigo_hash', 'intentos', 'expira_en', 'usado_en')"));
    }

    [Fact]
    public async Task Un_codigo_de_registro_se_guarda_y_la_base_rechaza_canal_proposito_e_intentos_invalidos()
    {
        var institucion = await CrearInstitucionAsync("codigos-uno");
        var valido = NuevoCodigo(institucion, CodigoVerificacion.PropositoRegistro);
        valido.RegistroPendienteId = await CrearRegistroPendienteAsync(institucion);
        await GuardarAsync(valido);

        var canal = NuevoCodigo(institucion, CodigoVerificacion.PropositoRegistro);
        canal.Canal = "paloma";
        Assert.Equal("ck_codigos_verificacion_canal", await RestriccionQueFallaAsync(canal));

        var proposito = NuevoCodigo(institucion, "otro");
        Assert.Equal("ck_codigos_verificacion_proposito", await RestriccionQueFallaAsync(proposito));

        var intentos = NuevoCodigo(institucion, CodigoVerificacion.PropositoRegistro);
        intentos.Intentos = -1;
        Assert.Equal("ck_codigos_verificacion_intentos", await RestriccionQueFallaAsync(intentos));
    }

    [Fact]
    public async Task El_proposito_de_invitacion_exige_invitacion_y_el_de_registro_la_prohibe()
    {
        var institucion = await CrearInstitucionAsync("codigos-dos");

        // Sin invitación_id (sin clave foránea que lo oculte) el propósito de invitación se rechaza.
        Assert.Equal(
            "ck_codigos_verificacion_invitacion",
            await RestriccionQueFallaAsync(NuevoCodigo(institucion, CodigoVerificacion.PropositoActivacionInvitacion)));

        var registroConInvitacion = NuevoCodigo(institucion, CodigoVerificacion.PropositoRegistro);
        registroConInvitacion.InvitacionId = Guid.NewGuid();
        Assert.Equal("ck_codigos_verificacion_invitacion", await RestriccionQueFallaAsync(registroConInvitacion));
    }

    [Fact]
    public async Task Los_codigos_se_aislan_por_institucion_con_el_filtro_global()
    {
        var primera = await CrearInstitucionAsync("codigos-tres");
        var segunda = await CrearInstitucionAsync("codigos-cuatro");
        var codigo = NuevoCodigo(primera, CodigoVerificacion.PropositoRegistro);
        codigo.RegistroPendienteId = await CrearRegistroPendienteAsync(primera);
        await GuardarAsync(codigo);

        using var deLaSegunda = Abrir(DeInstitucion(segunda));
        Assert.Empty(await deLaSegunda.Set<CodigoVerificacion>().ToListAsync(TestContext.Current.CancellationToken));

        using var deLaPrimera = Abrir(DeInstitucion(primera));
        Assert.Single(await deLaPrimera.Set<CodigoVerificacion>().ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task El_codigo_no_guarda_el_codigo_en_claro_solo_su_hash_y_no_hay_columna_para_el_codigo()
    {
        Assert.Equal(0, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'codigos_verificacion' " +
            "AND column_name IN ('codigo', 'valor')"));
    }

    // ---------- mensajes_salientes ----------

    [Fact]
    public async Task Las_columnas_de_mensajes_salientes_siguen_el_modelo_de_datos_con_datos_protegidos_en_bytea()
    {
        Assert.Equal(10, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'mensajes_salientes' AND column_name IN " +
            "('id', 'institucion_id', 'canal', 'plantilla', 'destinatario', 'parametros', 'estado', 'intentos', " +
            "'creado_en', 'enviado_en')"));
        Assert.Equal(2, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'mensajes_salientes' " +
            "AND data_type = 'bytea' AND column_name IN ('destinatario', 'parametros')"));
    }

    [Fact]
    public async Task Un_mensaje_de_institucion_y_uno_de_plataforma_se_guardan_y_cada_ambito_ve_solo_los_suyos()
    {
        var institucion = await CrearInstitucionAsync("mensajes-uno");
        var deInstitucion = NuevoMensaje(institucion);
        var dePlataforma = NuevoMensaje(null);
        await GuardarAsync(deInstitucion);
        await GuardarAsync(dePlataforma);

        using (var lectura = Abrir(DeInstitucion(institucion)))
        {
            var visibles = await lectura.Set<MensajeSaliente>().ToListAsync(TestContext.Current.CancellationToken);
            Assert.Contains(visibles, m => m.Id == deInstitucion.Id);
            Assert.DoesNotContain(visibles, m => m.Id == dePlataforma.Id);
        }

        using (var lectura = Abrir(Plataforma()))
        {
            var visibles = await lectura.Set<MensajeSaliente>().ToListAsync(TestContext.Current.CancellationToken);
            Assert.Contains(visibles, m => m.Id == dePlataforma.Id);
            Assert.DoesNotContain(visibles, m => m.Id == deInstitucion.Id);
        }
    }

    [Fact]
    public async Task La_base_rechaza_canal_estado_intentos_y_envio_incoherentes()
    {
        var institucion = await CrearInstitucionAsync("mensajes-dos");

        var canal = NuevoMensaje(institucion);
        canal.Canal = "paloma";
        Assert.Equal("ck_mensajes_salientes_canal", await RestriccionQueFallaAsync(canal));

        var estado = NuevoMensaje(institucion);
        estado.Estado = "otro";
        Assert.Equal("ck_mensajes_salientes_estado", await RestriccionQueFallaAsync(estado));

        var intentos = NuevoMensaje(institucion);
        intentos.Intentos = -1;
        Assert.Equal("ck_mensajes_salientes_intentos", await RestriccionQueFallaAsync(intentos));

        var enviadoSinFecha = NuevoMensaje(institucion);
        enviadoSinFecha.Estado = MensajeSaliente.EstadoEnviado;
        Assert.Equal("ck_mensajes_salientes_enviado", await RestriccionQueFallaAsync(enviadoSinFecha));
    }

    [Fact]
    public async Task Los_parametros_pueden_purgarse_y_quedar_nulos()
    {
        var institucion = await CrearInstitucionAsync("mensajes-tres");
        var mensaje = NuevoMensaje(institucion);
        mensaje.Parametros = null;

        await GuardarAsync(mensaje);
    }

    [Fact]
    public void Las_tres_entidades_tienen_su_filtro_global_segun_la_obligatoriedad_de_la_institucion()
    {
        using var contexto = Abrir(Plataforma());

        Assert.False(typeof(IPerteneceAInstitucion).IsAssignableFrom(typeof(Sesion)));
        Assert.False(typeof(IPerteneceAInstitucion).IsAssignableFrom(typeof(MensajeSaliente)));
        Assert.True(typeof(IPerteneceAInstitucion).IsAssignableFrom(typeof(CodigoVerificacion)));
        Assert.Single(contexto.Model.FindEntityType(typeof(Sesion))!.GetDeclaredQueryFilters());
        Assert.Single(contexto.Model.FindEntityType(typeof(MensajeSaliente))!.GetDeclaredQueryFilters());
        Assert.Single(contexto.Model.FindEntityType(typeof(CodigoVerificacion))!.GetDeclaredQueryFilters());
    }

    // ---------- Apoyo ----------

    private Sesion NuevaSesion(Guid? institucion, Guid usuario) => new()
    {
        InstitucionId = institucion,
        UsuarioId = usuario,
        Estado = Sesion.EstadoActiva,
        CreadaEn = _reloj.AhoraUtc,
        UltimoUso = _reloj.AhoraUtc,
        ExpiraInactividad = _reloj.AhoraUtc.AddMinutes(30),
        ExpiraAbsoluta = _reloj.AhoraUtc.AddHours(8),
    };

    private CodigoVerificacion NuevoCodigo(Guid institucion, string proposito) => new()
    {
        InstitucionId = institucion,
        RegistroPendienteId = Guid.NewGuid(),
        Canal = CodigoVerificacion.CanalCorreo,
        Proposito = proposito,
        CodigoHash = new string('a', 64),
        ExpiraEn = _reloj.AhoraUtc.AddMinutes(10),
    };

    private MensajeSaliente NuevoMensaje(Guid? institucion) => new()
    {
        InstitucionId = institucion,
        Canal = MensajeSaliente.CanalCorreo,
        Plantilla = "codigo_verificacion",
        Destinatario = [1, 2, 3],
        Parametros = [4, 5, 6],
        CreadoEn = _reloj.AhoraUtc,
    };

    private async Task<Guid> CrearUsuarioAsync(Guid? institucion, string dniIdx)
    {
        var usuario = new Usuario
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = institucion,
            NormalizedUserName = dniIdx,
            CorreoIdx = "correo-" + dniIdx,
            DniCifrado = [1],
            NombresCifrado = [2],
            CorreoCifrado = [3],
            CelularCifrado = [4],
            CreadoEn = _reloj.AhoraUtc,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            EsSuperadministrador = institucion is null,
        };
        await GuardarAsync(usuario);
        return usuario.Id;
    }

    private async Task<Guid> CrearInstitucionAsync(string subdominio)
    {
        var institucion = new Institucion
        {
            Nombre = "Institución " + subdominio,
            Tipo = Institucion.TipoPrivada,
            Subdominio = subdominio,
            ColorInstitucional = "#1F3A5F",
            CreadaEn = _reloj.AhoraUtc,
            ActualizadaEn = _reloj.AhoraUtc,
        };
        await GuardarAsync(institucion);
        return institucion.Id;
    }

    private async Task GuardarAsync(object entidad)
    {
        using var contexto = Abrir(Plataforma());
        contexto.Add(entidad);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<string?> RestriccionQueFallaAsync(object entidad)
        => (await ErrorDeBaseAsync(entidad)).ConstraintName;

    private async Task<PostgresException> ErrorDeBaseAsync(object entidad)
    {
        using var contexto = Abrir(Plataforma());
        contexto.Add(entidad);
        var excepcion = await Assert.ThrowsAsync<DbUpdateException>(
            () => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));
        return Assert.IsType<PostgresException>(excepcion.InnerException);
    }

    private static ContextoDeInstitucion Plataforma()
    {
        var contexto = new ContextoDeInstitucion();
        contexto.FijarPlataforma();
        return contexto;
    }

    private static ContextoDeInstitucion DeInstitucion(Guid id)
    {
        var contexto = new ContextoDeInstitucion();
        contexto.FijarInstitucion(id);
        return contexto;
    }

    private MesaPartesDbContext Abrir(ContextoDeInstitucion contexto)
    {
        var opciones = new DbContextOptionsBuilder<MesaPartesDbContext>()
            .UseNpgsql(new NpgsqlConnectionStringBuilder(postgres.CadenaDeConexion) { Database = _nombreBase }.ConnectionString)
            .Options;
        return new MesaPartesDbContext(opciones, contexto, _reloj);
    }

    /// <summary>Un registro pendiente real (T094): el código de registro ya tiene clave foránea hacia <c>registros_pendientes</c>.</summary>
    private async Task<Guid> CrearRegistroPendienteAsync(Guid institucion)
    {
        var id = Guid.CreateVersion7();
        var texto = Guid.CreateVersion7();
        await postgres.EjecutarEnBaseAsync(
            _nombreBase,
            "INSERT INTO textos_legales (id, tipo, version, titulo, contenido, contenido_hash, vigente_desde) " +
            $"VALUES ('{texto}', 'datos_personales', {Random.Shared.Next(10, int.MaxValue)}, 't', 'c', 'h', now());" +
            "INSERT INTO registros_pendientes (id, institucion_id, dni_idx, correo_idx, datos, contrasena_hash, terminos_notificacion_id, datos_personales_id, declaracion_jurada_id, creado_en, expira_en) " +
            $"VALUES ('{id}', '{institucion}', 'dni-{id:N}', 'correo-{id:N}', '\\x01', 'hash', '{texto}', '{texto}', '{texto}', now(), now() + interval '1 hour');",
            TestContext.Current.CancellationToken);
        return id;
    }

    private async Task<long> ContarAsync(string sql)
    {
        await using var conexion = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(postgres.CadenaDeConexion) { Database = _nombreBase }.ConnectionString);
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using var comando = new NpgsqlCommand(sql, conexion);
        return (long)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
