using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Infrastructure.Identidad;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

/// <summary>
/// T035 con PostgreSQL real: tabla <c>usuarios</c> de Identity (columnas, índices únicos de institución y de
/// plataforma, restricciones, filtro global y control de concurrencia) y tabla de tokens de Identity.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class UsuarioConfiguracionTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private readonly string _nombreBase = "t035_" + Guid.NewGuid().ToString("N");
    private readonly RelojSimulado _reloj = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

    public async ValueTask InitializeAsync()
    {
        await postgres.EjecutarScriptAsync($"CREATE DATABASE {_nombreBase};", TestContext.Current.CancellationToken);
        using var contexto = Abrir(PlataformaFijada());
        await contexto.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Las_columnas_de_usuarios_siguen_el_modelo_de_datos()
    {
        Assert.Equal(20, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'usuarios' AND column_name IN " +
            "('id', 'institucion_id', 'dni', 'dni_idx', 'nombres', 'correo', 'correo_idx', 'celular', 'correo_verificado', " +
            "'celular_verificado', 'hash_contrasena', 'sello_seguridad', 'clave_autenticador', 'segundo_factor_activo', " +
            "'ultimo_paso_totp', 'intentos_fallidos', 'bloqueado_hasta', 'estado', 'es_superadministrador', " +
            "'contrasena_cambiada_en')"));
        Assert.Equal(1, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'usuarios' AND column_name = 'creado_en'"));
    }

    [Fact]
    public async Task Los_datos_personales_y_la_clave_del_autenticador_son_bytea_y_los_indices_son_texto()
    {
        Assert.Equal(5, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'usuarios' AND data_type = 'bytea' " +
            "AND column_name IN ('dni', 'nombres', 'correo', 'celular', 'clave_autenticador')"));
        Assert.Equal(2, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'usuarios' AND data_type = 'character varying' " +
            "AND column_name IN ('dni_idx', 'correo_idx')"));
        Assert.Equal(1, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'usuarios' " +
            "AND column_name = 'ultimo_paso_totp' AND data_type = 'bigint' AND is_nullable = 'YES'"));
    }

    [Fact]
    public async Task La_tabla_no_tiene_columnas_de_email_telefono_nombre_de_usuario_ni_sello_de_concurrencia_de_Identity()
    {
        Assert.Equal(0, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'usuarios' AND column_name IN " +
            "('email', 'normalized_email', 'email_confirmed', 'phone_number', 'phone_number_confirmed', 'user_name', " +
            "'normalized_user_name', 'concurrency_stamp', 'lockout_enabled', 'password_hash', 'security_stamp')"));
    }

    [Fact]
    public async Task Un_mismo_dni_se_crea_en_dos_instituciones_pero_no_dos_veces_en_la_misma()
    {
        var primera = await CrearInstitucionAsync("usuarios-uno");
        var segunda = await CrearInstitucionAsync("usuarios-dos");

        await GuardarAsync(NuevoUsuario(primera, "dni-igual", "correo-a"));
        await GuardarAsync(NuevoUsuario(segunda, "dni-igual", "correo-a"));

        Assert.Equal("ux_usuarios_institucion_dni", await RestriccionQueFallaAsync(NuevoUsuario(primera, "dni-igual", "correo-b")));
        Assert.Equal("ux_usuarios_institucion_correo", await RestriccionQueFallaAsync(NuevoUsuario(primera, "dni-otro", "correo-a")));
    }

    [Fact]
    public async Task Los_superadministradores_no_pueden_repetir_dni_ni_correo()
    {
        await GuardarAsync(NuevoSuperadministrador("dni-super", "correo-super"));

        Assert.Equal("ux_usuarios_plataforma_dni", await RestriccionQueFallaAsync(NuevoSuperadministrador("dni-super", "correo-otro")));
        Assert.Equal("ux_usuarios_plataforma_correo", await RestriccionQueFallaAsync(NuevoSuperadministrador("dni-otro", "correo-super")));
    }

    [Fact]
    public async Task Un_superadministrador_y_una_cuenta_de_institucion_pueden_compartir_dni()
    {
        var institucion = await CrearInstitucionAsync("usuarios-tres");

        await GuardarAsync(NuevoSuperadministrador("dni-compartido", "correo-super-2"));
        await GuardarAsync(NuevoUsuario(institucion, "dni-compartido", "correo-inst-2"));
    }

    [Fact]
    public async Task La_base_rechaza_estados_invalidos_superadministradores_con_institucion_y_la_institucion_inexistente()
    {
        var institucion = await CrearInstitucionAsync("usuarios-cuatro");

        var estadoInvalido = NuevoUsuario(institucion, "dni-estado", "correo-estado");
        estadoInvalido.Estado = "otro";
        Assert.Equal("ck_usuarios_estado", await RestriccionQueFallaAsync(estadoInvalido));

        var superConInstitucion = NuevoUsuario(institucion, "dni-super-inst", "correo-super-inst");
        superConInstitucion.EsSuperadministrador = true;
        Assert.Equal("ck_usuarios_superadministrador_sin_institucion", await RestriccionQueFallaAsync(superConInstitucion));

        var sinInstitucion = await ErrorDeBaseAsync(NuevoUsuario(Guid.NewGuid(), "dni-fk", "correo-fk"));
        Assert.Equal("23503", sinInstitucion.SqlState);
    }

    [Fact]
    public async Task El_identificador_es_un_uuid_v7_generado_por_la_aplicacion()
    {
        var institucion = await CrearInstitucionAsync("usuarios-cinco");
        var usuario = NuevoUsuario(institucion, "dni-id", "correo-id");
        usuario.Id = Guid.Empty;

        await GuardarAsync(usuario);

        Assert.True(Identificadores.EsUuidV7(usuario.Id));
    }

    [Fact]
    public async Task El_filtro_global_muestra_a_cada_institucion_solo_sus_cuentas_y_a_la_plataforma_solo_las_suyas()
    {
        var primera = await CrearInstitucionAsync("usuarios-seis");
        var segunda = await CrearInstitucionAsync("usuarios-siete");
        await GuardarAsync(NuevoUsuario(primera, "dni-a", "correo-a-filtro"));
        await GuardarAsync(NuevoUsuario(segunda, "dni-b", "correo-b-filtro"));
        await GuardarAsync(NuevoSuperadministrador("dni-s", "correo-s-filtro"));

        using (var deLaPrimera = Abrir(InstitucionFijada(primera)))
        {
            var visibles = await deLaPrimera.Set<Usuario>().ToListAsync(TestContext.Current.CancellationToken);
            Assert.All(visibles, u => Assert.Equal(primera, u.InstitucionId));
            Assert.Contains(visibles, u => u.NormalizedUserName == "dni-a");
            Assert.DoesNotContain(visibles, u => u.NormalizedUserName == "dni-b");
        }

        using (var deLaPlataforma = Abrir(PlataformaFijada()))
        {
            var visibles = await deLaPlataforma.Set<Usuario>().ToListAsync(TestContext.Current.CancellationToken);
            Assert.All(visibles, u => Assert.Null(u.InstitucionId));
            Assert.Contains(visibles, u => u.NormalizedUserName == "dni-s");
        }
    }

    [Fact]
    public async Task Sin_institucion_fijada_ni_plataforma_la_consulta_de_usuarios_falla_cerrado()
    {
        using var sinFijar = Abrir(new ContextoDeInstitucion());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => sinFijar.Set<Usuario>().ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task La_actualizacion_concurrente_de_un_usuario_se_detecta()
    {
        var institucion = await CrearInstitucionAsync("usuarios-ocho");
        var usuario = NuevoUsuario(institucion, "dni-conc", "correo-conc");
        await GuardarAsync(usuario);

        using var primero = Abrir(InstitucionFijada(institucion));
        using var segundo = Abrir(InstitucionFijada(institucion));
        var delPrimero = await primero.Set<Usuario>().SingleAsync(u => u.Id == usuario.Id, TestContext.Current.CancellationToken);
        var delSegundo = await segundo.Set<Usuario>().SingleAsync(u => u.Id == usuario.Id, TestContext.Current.CancellationToken);

        delPrimero.AccessFailedCount = 1;
        await primero.SaveChangesAsync(TestContext.Current.CancellationToken);
        delSegundo.AccessFailedCount = 2;

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
            () => segundo.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task La_tabla_de_tokens_guarda_los_codigos_por_usuario_y_se_borra_con_el_usuario()
    {
        Assert.Equal(3, await ContarAsync(
            "SELECT count(*) FROM information_schema.key_column_usage WHERE table_name = 'tokens_usuario' " +
            "AND constraint_name = 'pk_tokens_usuario'"));

        var institucion = await CrearInstitucionAsync("usuarios-nueve");
        var usuario = NuevoUsuario(institucion, "dni-token", "correo-token");
        await GuardarAsync(usuario);
        await GuardarAsync(new IdentityUserToken<Guid>
        {
            UserId = usuario.Id,
            LoginProvider = "[AspNetUserStore]",
            Name = "RecoveryCodes",
            Value = "indice1;indice2",
        });
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM tokens_usuario WHERE usuario_id = '{usuario.Id}'"));

        using (var borrado = Abrir(InstitucionFijada(institucion)))
        {
            borrado.Remove(await borrado.Set<Usuario>().SingleAsync(u => u.Id == usuario.Id, TestContext.Current.CancellationToken));
            await borrado.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(0, await ContarAsync($"SELECT count(*) FROM tokens_usuario WHERE usuario_id = '{usuario.Id}'"));
    }

    [Fact]
    public async Task El_filtro_global_de_tokens_solo_muestra_los_de_usuarios_visibles_y_falla_cerrado_sin_contexto()
    {
        var primera = await CrearInstitucionAsync("tokens-uno");
        var segunda = await CrearInstitucionAsync("tokens-dos");
        var deLaPrimera = NuevoUsuario(primera, "dni-tok-a", "correo-tok-a");
        var deLaSegunda = NuevoUsuario(segunda, "dni-tok-b", "correo-tok-b");
        var superadmin = NuevoSuperadministrador("dni-tok-s", "correo-tok-s");
        foreach (var usuario in new[] { deLaPrimera, deLaSegunda, superadmin })
        {
            await GuardarAsync(usuario);
            await GuardarAsync(new IdentityUserToken<Guid>
            {
                UserId = usuario.Id,
                LoginProvider = "[AspNetUserStore]",
                Name = "RecoveryCodes",
                Value = "indice",
            });
        }

        using (var comoPrimera = Abrir(InstitucionFijada(primera)))
        {
            var tokens = await comoPrimera.Set<IdentityUserToken<Guid>>().ToListAsync(TestContext.Current.CancellationToken);
            Assert.Equal([deLaPrimera.Id], tokens.Select(t => t.UserId));
        }

        using (var comoPlataforma = Abrir(PlataformaFijada()))
        {
            var tokens = await comoPlataforma.Set<IdentityUserToken<Guid>>().ToListAsync(TestContext.Current.CancellationToken);
            Assert.Equal([superadmin.Id], tokens.Select(t => t.UserId));
        }

        using var sinFijar = Abrir(new ContextoDeInstitucion());
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => sinFijar.Set<IdentityUserToken<Guid>>().ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Usuario_usa_el_indice_ciego_como_nombre_de_usuario_y_siempre_tiene_el_bloqueo_habilitado()
    {
        var usuario = new Usuario { UserName = "indice-ciego" };

        Assert.Equal("indice-ciego", usuario.NormalizedUserName);
        Assert.True(usuario.LockoutEnabled);
        Assert.Equal(Usuario.EstadoActivo, usuario.Estado);
        Assert.False(usuario.EsSuperadministrador);
    }

    [Fact]
    public void Usuario_no_implementa_IPerteneceAInstitucion_porque_su_institucion_es_opcional()
    {
        Assert.False(typeof(IPerteneceAInstitucion).IsAssignableFrom(typeof(Usuario)));

        using var contexto = Abrir(PlataformaFijada());
        Assert.Single(contexto.Model.FindEntityType(typeof(Usuario))!.GetDeclaredQueryFilters());
    }

    // ---------- Apoyo ----------

    private Usuario NuevoUsuario(Guid? institucion, string dniIdx, string correoIdx) => new()
    {
        Id = Guid.CreateVersion7(),
        InstitucionId = institucion,
        NormalizedUserName = dniIdx,
        CorreoIdx = correoIdx,
        DniCifrado = [1],
        NombresCifrado = [2],
        CorreoCifrado = [3],
        CelularCifrado = [4],
        CreadoEn = _reloj.AhoraUtc,
        SecurityStamp = Guid.NewGuid().ToString("N"),
    };

    private Usuario NuevoSuperadministrador(string dniIdx, string correoIdx)
    {
        var usuario = NuevoUsuario(null, dniIdx, correoIdx);
        usuario.EsSuperadministrador = true;
        return usuario;
    }

    private static ContextoDeInstitucion PlataformaFijada()
    {
        var contexto = new ContextoDeInstitucion();
        contexto.FijarPlataforma();
        return contexto;
    }

    private static ContextoDeInstitucion InstitucionFijada(Guid id)
    {
        var contexto = new ContextoDeInstitucion();
        contexto.FijarInstitucion(id);
        return contexto;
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
        using var contexto = Abrir(PlataformaFijada());
        contexto.Add(entidad);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<string?> RestriccionQueFallaAsync(object entidad)
        => (await ErrorDeBaseAsync(entidad)).ConstraintName;

    private async Task<PostgresException> ErrorDeBaseAsync(object entidad)
    {
        using var contexto = Abrir(PlataformaFijada());
        contexto.Add(entidad);
        var excepcion = await Assert.ThrowsAsync<DbUpdateException>(
            () => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));
        return Assert.IsType<PostgresException>(excepcion.InnerException);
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
