using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Invitaciones;
using MesaPartes.Domain.Verificacion;
using MesaPartes.Infrastructure.Identidad;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

/// <summary>T037 con PostgreSQL real: tabla <c>invitaciones</c>, sus restricciones, su filtro y su relación con los códigos.</summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class InvitacionConfiguracionTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private readonly string _nombreBase = "t037_" + Guid.NewGuid().ToString("N");
    private readonly RelojSimulado _reloj = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

    public async ValueTask InitializeAsync()
    {
        await postgres.EjecutarScriptAsync($"CREATE DATABASE {_nombreBase};", TestContext.Current.CancellationToken);
        using var contexto = Abrir(Plataforma());
        await contexto.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Las_columnas_de_invitaciones_siguen_el_modelo_de_datos_con_nombres_y_correo_en_bytea()
    {
        Assert.Equal(12, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'invitaciones' AND column_name IN " +
            "('id', 'institucion_id', 'usuario_id', 'nombres', 'correo', 'correo_idx', 'rol', 'area_id', 'token_hash', " +
            "'expira_en', 'usada_en', 'creada_por')"));
        Assert.Equal(2, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'invitaciones' " +
            "AND data_type = 'bytea' AND column_name IN ('nombres', 'correo')"));
    }

    [Fact]
    public async Task Una_invitacion_valida_se_guarda_con_identificador_uuid_v7()
    {
        var (institucion, creador) = await CrearInstitucionConCreadorAsync("invitaciones-uno");
        var invitacion = NuevaInvitacion(institucion, creador, "token-1");
        invitacion.Id = Guid.Empty;

        await GuardarAsync(invitacion);

        Assert.True(Identificadores.EsUuidV7(invitacion.Id));
    }

    [Fact]
    public async Task El_hash_del_token_es_unico()
    {
        var (institucion, creador) = await CrearInstitucionConCreadorAsync("invitaciones-dos");
        await GuardarAsync(NuevaInvitacion(institucion, creador, "token-repetido"));

        Assert.Equal(
            "ux_invitaciones_token_hash",
            await RestriccionQueFallaAsync(NuevaInvitacion(institucion, creador, "token-repetido")));
    }

    [Theory]
    [InlineData(Invitacion.RolMesaPartes)]
    [InlineData(Invitacion.RolDirector)]
    [InlineData(Invitacion.RolAdministradorInstitucion)]
    public async Task Los_roles_sin_area_obligatoria_se_aceptan_sin_area(string rol)
    {
        var (institucion, creador) = await CrearInstitucionConCreadorAsync("inv-rol-" + rol.Length);
        var invitacion = NuevaInvitacion(institucion, creador, "token-" + rol);
        invitacion.Rol = rol;

        await GuardarAsync(invitacion);
    }

    [Fact]
    public async Task La_base_rechaza_un_rol_desconocido_y_un_responsable_de_area_sin_area()
    {
        var (institucion, creador) = await CrearInstitucionConCreadorAsync("invitaciones-tres");

        var desconocido = NuevaInvitacion(institucion, creador, "token-rol");
        desconocido.Rol = "jefe";
        Assert.Equal("ck_invitaciones_rol", await RestriccionQueFallaAsync(desconocido));

        var sinArea = NuevaInvitacion(institucion, creador, "token-area");
        sinArea.Rol = Invitacion.RolResponsableArea;
        Assert.Equal("ck_invitaciones_area_responsable", await RestriccionQueFallaAsync(sinArea));

        var conArea = NuevaInvitacion(institucion, creador, "token-con-area");
        conArea.Rol = Invitacion.RolResponsableArea;
        conArea.AreaId = Guid.CreateVersion7();
        await GuardarAsync(conArea);
    }

    [Fact]
    public async Task La_base_exige_institucion_creador_y_cuenta_existentes()
    {
        var (institucion, creador) = await CrearInstitucionConCreadorAsync("invitaciones-cuatro");

        Assert.Equal("23503", (await ErrorDeBaseAsync(NuevaInvitacion(Guid.NewGuid(), creador, "token-fk-inst"))).SqlState);
        Assert.Equal("23503", (await ErrorDeBaseAsync(NuevaInvitacion(institucion, Guid.NewGuid(), "token-fk-creador"))).SqlState);

        var cuentaInexistente = NuevaInvitacion(institucion, creador, "token-fk-usuario");
        cuentaInexistente.UsuarioId = Guid.NewGuid();
        Assert.Equal("23503", (await ErrorDeBaseAsync(cuentaInexistente)).SqlState);
    }

    [Fact]
    public async Task Una_invitacion_puede_apuntar_a_una_cuenta_existente()
    {
        var (institucion, creador) = await CrearInstitucionConCreadorAsync("invitaciones-cinco");
        var invitacion = NuevaInvitacion(institucion, creador, "token-cuenta");
        invitacion.UsuarioId = creador;

        await GuardarAsync(invitacion);
    }

    [Fact]
    public async Task Los_codigos_de_activacion_pertenecen_a_la_invitacion_y_se_borran_con_ella()
    {
        var (institucion, creador) = await CrearInstitucionConCreadorAsync("invitaciones-seis");
        var invitacion = NuevaInvitacion(institucion, creador, "token-codigos");
        await GuardarAsync(invitacion);
        await GuardarAsync(new CodigoVerificacion
        {
            InstitucionId = institucion,
            InvitacionId = invitacion.Id,
            Canal = CodigoVerificacion.CanalSms,
            Proposito = CodigoVerificacion.PropositoActivacionInvitacion,
            CodigoHash = new string('b', 64),
            ExpiraEn = _reloj.AhoraUtc.AddMinutes(10),
        });

        var inexistente = await ErrorDeBaseAsync(new CodigoVerificacion
        {
            InstitucionId = institucion,
            InvitacionId = Guid.NewGuid(),
            Canal = CodigoVerificacion.CanalSms,
            Proposito = CodigoVerificacion.PropositoActivacionInvitacion,
            CodigoHash = new string('b', 64),
            ExpiraEn = _reloj.AhoraUtc.AddMinutes(10),
        });
        Assert.Equal("23503", inexistente.SqlState);

        using (var borrado = Abrir(DeInstitucion(institucion)))
        {
            borrado.Remove(await borrado.Set<Invitacion>().SingleAsync(i => i.Id == invitacion.Id, TestContext.Current.CancellationToken));
            await borrado.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(0, await ContarAsync($"SELECT count(*) FROM codigos_verificacion WHERE invitacion_id = '{invitacion.Id}'"));
    }

    [Fact]
    public async Task Las_invitaciones_se_aislan_por_institucion_con_el_filtro_global()
    {
        var (primera, creadorPrimera) = await CrearInstitucionConCreadorAsync("invitaciones-siete");
        var (segunda, _) = await CrearInstitucionConCreadorAsync("invitaciones-ocho");
        var invitacion = NuevaInvitacion(primera, creadorPrimera, "token-aislada");
        await GuardarAsync(invitacion);

        using var deLaSegunda = Abrir(DeInstitucion(segunda));
        Assert.Empty(await deLaSegunda.Set<Invitacion>().ToListAsync(TestContext.Current.CancellationToken));

        using var deLaPrimera = Abrir(DeInstitucion(primera));
        Assert.Contains(
            await deLaPrimera.Set<Invitacion>().ToListAsync(TestContext.Current.CancellationToken), i => i.Id == invitacion.Id);
    }

    [Fact]
    public void Invitacion_implementa_IPerteneceAInstitucion_y_tiene_filtro_global()
    {
        using var contexto = Abrir(Plataforma());

        Assert.True(typeof(IPerteneceAInstitucion).IsAssignableFrom(typeof(Invitacion)));
        Assert.Single(contexto.Model.FindEntityType(typeof(Invitacion))!.GetDeclaredQueryFilters());
    }

    // ---------- Apoyo ----------

    private Invitacion NuevaInvitacion(Guid institucion, Guid creador, string tokenHash) => new()
    {
        InstitucionId = institucion,
        Nombres = [1, 2],
        Correo = [3, 4],
        CorreoIdx = "correo-idx-" + tokenHash,
        Rol = Invitacion.RolAdministradorInstitucion,
        TokenHash = tokenHash,
        ExpiraEn = _reloj.AhoraUtc.AddHours(72),
        CreadaPor = creador,
    };

    private async Task<(Guid Institucion, Guid Creador)> CrearInstitucionConCreadorAsync(string subdominio)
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

        var creador = new Usuario
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = null,
            NormalizedUserName = "dni-" + subdominio,
            CorreoIdx = "correo-" + subdominio,
            DniCifrado = [1],
            NombresCifrado = [2],
            CorreoCifrado = [3],
            CelularCifrado = [4],
            CreadoEn = _reloj.AhoraUtc,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            EsSuperadministrador = true,
        };
        await GuardarAsync(creador);
        return (institucion.Id, creador.Id);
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

    private async Task<long> ContarAsync(string sql)
    {
        await using var conexion = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(postgres.CadenaDeConexion) { Database = _nombreBase }.ConnectionString);
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using var comando = new NpgsqlCommand(sql, conexion);
        return (long)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
