using System.Buffers.Text;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.PocIdentidad;

/// <summary>
/// Prueba de concepto de R-04 (T026), segunda versión, con PostgreSQL real. Identity se usa solo para contraseña,
/// bloqueo, TOTP y códigos de recuperación (sin ProtectPersonalData ni ILookupProtector). El nombre de usuario es el
/// índice ciego HMAC del DNI (clave por institución). Los datos personales viven en columnas propias cifradas con
/// AES-256-GCM y datos asociados <c>institucion|tabla|columna|fila</c>. La clave maestra se genera al azar en cada
/// ejecución y vive solo en memoria (<see cref="ProveedorDeClavesEnMemoria"/>).
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class PocIdentidadTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string ContrasenaDePrueba = "frase-larga-de-prueba-2026";
    private const string ErrorSinContexto = "institución fijada";

    private readonly string _nombreBase = "poc_" + Guid.NewGuid().ToString("N");
    private ServiceProvider _servicios = null!;
    private string _cadenaDeConexion = null!;

    public async ValueTask InitializeAsync()
    {
        var resultado = await postgres.EjecutarScriptAsync(
            $"CREATE DATABASE {_nombreBase};", TestContext.Current.CancellationToken);
        Assert.Equal(0, resultado.ExitCode);

        _cadenaDeConexion = new NpgsqlConnectionStringBuilder(postgres.CadenaDeConexion)
        {
            Database = _nombreBase,
        }.ConnectionString;

        var coleccion = new ServiceCollection();
        coleccion.AddLogging();
        coleccion.AddDataProtection();
        coleccion.AddSingleton<IProveedorDeClaves, ProveedorDeClavesEnMemoria>();
        coleccion.AddScoped<ContextoDeInstitucion>();
        coleccion.AddScoped<IContextoDeInstitucion>(p => p.GetRequiredService<ContextoDeInstitucion>());
        coleccion.AddScoped<ProtectorDeDatos>();
        coleccion.AddScoped<CalculadorDeIndiceCiego>();
        coleccion.AddScoped<FabricaDeUsuarios>();
        coleccion.AddSingleton<InterceptorDeCifradoDeUsuarios>();
        coleccion.AddDbContext<IdentidadDbContext>((proveedor, opciones) => opciones
            .UseNpgsql(_cadenaDeConexion)
            .AddInterceptors(proveedor.GetRequiredService<InterceptorDeCifradoDeUsuarios>()));
        coleccion.AddIdentityCore<Usuario>(o =>
            {
                o.User.RequireUniqueEmail = false;
                o.User.AllowedUserNameCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
                o.Password.RequiredLength = 12;
                o.Password.RequireDigit = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Password.RequiredUniqueChars = 1;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<IdentidadDbContext>()
            .AddUserStore<AlmacenDeUsuarios<IdentidadDbContext>>()
            .AddDefaultTokenProviders();
        coleccion.AddScoped<ILookupNormalizer, NormalizadorSinCambios>();
        _servicios = coleccion.BuildServiceProvider();

        using var ambito = _servicios.CreateScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<IdentidadDbContext>();
        await contexto.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync() => await _servicios.DisposeAsync();

    // ---------- Alta, lectura y búsqueda ----------

    [Fact]
    public async Task El_alta_guarda_datos_cifrados_sin_columnas_de_identity_y_la_lectura_los_descifra()
    {
        var institucion = Guid.NewGuid();
        Guid id;
        string indiceEsperado;
        using (var ambito = Abrir(institucion))
        {
            var cronometro = Stopwatch.StartNew();
            var usuario = await CrearAsync(ambito, "45678901", "ana.quispe@ejemplo.pe");
            cronometro.Stop();
            Informar($"Alta de usuario (hash de contraseña + cifrado + inserción): {cronometro.ElapsedMilliseconds} ms");
            id = usuario.Id;
            indiceEsperado = ambito.ServiceProvider.GetRequiredService<FabricaDeUsuarios>().IndiceDeDni("45678901");
            Assert.NotEqual(Guid.Empty, usuario.Id);
            Assert.Equal(7, ((byte)usuario.Id.ToByteArray(bigEndian: true)[6] >> 4)); // UUID v7 generado por la aplicación
        }

        var fila = await LeerFilaCrudaAsync(id);
        Assert.Equal(indiceEsperado, fila.DniIdx);
        Assert.DoesNotContain("45678901", fila.DniIdx, StringComparison.Ordinal);
        foreach (var (columna, valor) in new List<(string, string)>
                 {
                     ("dni", "45678901"), ("correo", "ana.quispe@ejemplo.pe"), ("celular", "999888777"), ("nombres", "Ana Quispe"),
                 })
        {
            Assert.False(Contiene(fila.Cifrados[columna], valor), $"La columna {columna} contiene el valor en claro.");
        }

        Assert.DoesNotContain(ContrasenaDePrueba, fila.HashDeContrasena, StringComparison.Ordinal);
        Assert.Equal(0, await ContarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'AspNetUsers' " +
            "AND column_name IN ('UserName', 'Email', 'NormalizedEmail', 'PhoneNumber')"));

        using var lectura = Abrir(institucion);
        var leido = await BuscarPorDniAsync(lectura, "45678901");
        Assert.NotNull(leido);
        Assert.Equal(id, leido.Id);
        Assert.Equal("45678901", leido.Dni);
        Assert.Equal("ana.quispe@ejemplo.pe", leido.Correo);
        Assert.Equal("999888777", leido.Celular);
        Assert.Equal("Ana Quispe", leido.Nombres);
        Assert.Null(leido.Email);
        Assert.Null(leido.PhoneNumber);
    }

    [Fact]
    public async Task La_busqueda_por_dni_y_por_correo_usa_la_clave_de_cada_institucion_y_no_cruza_a_otra()
    {
        var institucionA = Guid.NewGuid();
        var institucionB = Guid.NewGuid();
        string indiceA;
        string indiceB;

        using (var ambito = Abrir(institucionA))
        {
            await CrearAsync(ambito, "11112222", "comun@ejemplo.pe");
            await CrearAsync(ambito, "33334444", "solo.a@ejemplo.pe");
            indiceA = ambito.ServiceProvider.GetRequiredService<FabricaDeUsuarios>().IndiceDeDni("11112222");
        }

        using (var ambito = Abrir(institucionB))
        {
            await CrearAsync(ambito, "11112222", "comun@ejemplo.pe");
            indiceB = ambito.ServiceProvider.GetRequiredService<FabricaDeUsuarios>().IndiceDeDni("11112222");
        }

        // Clave de índice por institución: el mismo DNI produce índices distintos.
        Assert.NotEqual(indiceA, indiceB);

        using (var ambito = Abrir(institucionA))
        {
            var cronometro = Stopwatch.StartNew();
            const int Repeticiones = 25;
            Usuario? deA = null;
            for (var i = 0; i < Repeticiones; i++)
            {
                deA = await BuscarPorDniAsync(ambito, "11112222");
            }

            cronometro.Stop();
            Informar($"Búsqueda por DNI con descifrado: {cronometro.Elapsed.TotalMilliseconds / Repeticiones:F1} ms promedio ({Repeticiones} búsquedas)");
            Assert.NotNull(deA);
            Assert.Equal(institucionA, deA.InstitucionId);

            var indiceCorreo = ambito.ServiceProvider.GetRequiredService<CalculadorDeIndiceCiego>().DeCorreo(" COMUN@ejemplo.pe ");
            var contexto = ambito.ServiceProvider.GetRequiredService<IdentidadDbContext>();
            var porCorreo = await contexto.Users.SingleOrDefaultAsync(
                u => u.InstitucionId == institucionA && u.CorreoIdx == indiceCorreo, TestContext.Current.CancellationToken);
            Assert.NotNull(porCorreo);
            Assert.Equal(deA.Id, porCorreo.Id);
        }

        using (var ambito = Abrir(institucionB))
        {
            var deB = await BuscarPorDniAsync(ambito, "11112222");
            Assert.NotNull(deB);
            Assert.Equal(institucionB, deB.InstitucionId);

            // Un DNI que solo existe en A no se encuentra desde B.
            Assert.Null(await BuscarPorDniAsync(ambito, "33334444"));
        }
    }

    // ---------- Unicidad ----------

    [Fact]
    public async Task El_mismo_dni_se_registra_en_dos_instituciones_pero_no_dos_veces_en_la_misma()
    {
        var institucionA = Guid.NewGuid();
        var institucionB = Guid.NewGuid();

        using (var ambito = Abrir(institucionA))
        {
            await CrearAsync(ambito, "55556666", "uno@ejemplo.pe");

            // Identity lo rechaza por nombre de usuario duplicado.
            var (_, repetido) = await IntentarCrearAsync(ambito, "55556666", "otro@ejemplo.pe");
            Assert.False(repetido.Succeeded);
            Assert.Contains(repetido.Errors, e => e.Code == nameof(IdentityErrorDescriber.DuplicateUserName));

            // Sin pasar por el validador, el índice único compuesto lo impide igualmente.
            var fabrica = ambito.ServiceProvider.GetRequiredService<FabricaDeUsuarios>();
            var contexto = ambito.ServiceProvider.GetRequiredService<IdentidadDbContext>();
            contexto.Users.Add(fabrica.Crear("55556666", "tercero@ejemplo.pe", "999888777", "Tercero"));
            var excepcion = await Assert.ThrowsAsync<DbUpdateException>(
                () => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));
            Assert.Contains("ux_usuarios_institucion_dni", excepcion.InnerException?.Message ?? string.Empty, StringComparison.Ordinal);
        }

        // El mismo DNI en otra institución es una cuenta independiente (FR-011).
        using (var ambito = Abrir(institucionB))
        {
            await CrearAsync(ambito, "55556666", "uno@ejemplo.pe");
        }

        // El índice único global de Identity ya no existe; solo hay índices compuestos y parciales.
        Assert.Equal(0, await ContarAsync(
            "SELECT count(*) FROM pg_indexes WHERE tablename = 'AspNetUsers' AND indexname = 'UserNameIndex'"));
        Assert.Equal(0, await ContarAsync(
            "SELECT count(*) FROM pg_indexes WHERE tablename = 'AspNetUsers' AND indexdef LIKE '%UNIQUE%' " +
            "AND indexdef LIKE '%(dni_idx)%' AND indexdef NOT LIKE '%WHERE%'"));
        Assert.Equal(1, await ContarAsync(
            "SELECT count(*) FROM pg_indexes WHERE indexname = 'ux_usuarios_institucion_dni' " +
            "AND indexdef LIKE '%(institucion_id, dni_idx)%'"));
    }

    [Fact]
    public async Task Un_correo_repetido_en_la_misma_institucion_se_rechaza_por_el_indice_unico()
    {
        var institucion = Guid.NewGuid();
        using var ambito = Abrir(institucion);
        await CrearAsync(ambito, "77778888", "repetido@ejemplo.pe");

        var excepcion = await Assert.ThrowsAsync<DbUpdateException>(
            () => IntentarCrearAsync(ambito, "88889999", "Repetido@Ejemplo.pe"));
        Assert.Contains("ux_usuarios_institucion_correo", excepcion.InnerException?.Message ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Las_cuentas_de_plataforma_requieren_el_ambito_explicito_y_usan_indices_parciales_propios()
    {
        string indicePlataforma;
        using (var ambito = AbrirPlataforma())
        {
            var superadministrador = await CrearAsync(ambito, "90000001", "super1@ejemplo.pe");
            Assert.Null(superadministrador.InstitucionId);
            indicePlataforma = ambito.ServiceProvider.GetRequiredService<FabricaDeUsuarios>().IndiceDeDni("90000001");

            var (_, repetido) = await IntentarCrearAsync(ambito, "90000001", "super2@ejemplo.pe");
            Assert.False(repetido.Succeeded);

            // PostgreSQL trata los nulos como distintos: sin el índice parcial este duplicado entraría.
            var fabrica = ambito.ServiceProvider.GetRequiredService<FabricaDeUsuarios>();
            var contexto = ambito.ServiceProvider.GetRequiredService<IdentidadDbContext>();
            contexto.Users.Add(fabrica.Crear("90000001", "super3@ejemplo.pe", "999888777", "Super Tres"));
            var excepcion = await Assert.ThrowsAsync<DbUpdateException>(
                () => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));
            Assert.Contains("ux_usuarios_plataforma_dni", excepcion.InnerException?.Message ?? string.Empty, StringComparison.Ordinal);
        }

        using (var ambito = AbrirPlataforma())
        {
            var leido = await BuscarPorDniAsync(ambito, "90000001");
            Assert.NotNull(leido);
            Assert.Equal("super1@ejemplo.pe", leido.Correo);
        }

        // La plataforma tiene su propia clave de índice: el mismo DNI no coincide con el de una institución.
        using var deInstitucion = Abrir(Guid.NewGuid());
        Assert.NotEqual(indicePlataforma, deInstitucion.ServiceProvider.GetRequiredService<FabricaDeUsuarios>().IndiceDeDni("90000001"));
    }

    // ---------- Contraseña, bloqueo, TOTP y códigos de recuperación ----------

    [Fact]
    public async Task La_contrasena_se_verifica_con_el_hasher_de_identity()
    {
        using var ambito = Abrir(Guid.NewGuid());
        await CrearAsync(ambito, "12121212", "clave@ejemplo.pe");
        var usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        var usuario = await BuscarPorDniAsync(ambito, "12121212");
        Assert.NotNull(usuario);

        var cronometro = Stopwatch.StartNew();
        Assert.True(await usuarios.CheckPasswordAsync(usuario, ContrasenaDePrueba));
        cronometro.Stop();
        Informar($"Verificación de contraseña (PBKDF2 de Identity): {cronometro.ElapsedMilliseconds} ms");
        Assert.False(await usuarios.CheckPasswordAsync(usuario, "otra-frase-incorrecta"));

        var fabrica = ambito.ServiceProvider.GetRequiredService<FabricaDeUsuarios>();
        var corta = await usuarios.CreateAsync(fabrica.Crear("13131313", "corta@ejemplo.pe", "999888777", "Corta"), "corta");
        Assert.False(corta.Succeeded);
    }

    [Fact]
    public async Task Cinco_intentos_fallidos_bloquean_la_cuenta_por_quince_minutos()
    {
        using var ambito = Abrir(Guid.NewGuid());
        await CrearAsync(ambito, "14141414", "bloqueo@ejemplo.pe");
        var usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        var usuario = await BuscarPorDniAsync(ambito, "14141414");
        Assert.NotNull(usuario);

        for (var i = 0; i < 4; i++)
        {
            await usuarios.AccessFailedAsync(usuario);
            Assert.False(await usuarios.IsLockedOutAsync(usuario));
        }

        await usuarios.AccessFailedAsync(usuario);
        Assert.True(await usuarios.IsLockedOutAsync(usuario));

        var hasta = await usuarios.GetLockoutEndDateAsync(usuario);
        Assert.NotNull(hasta);
        Assert.InRange(hasta.Value - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15));
    }

    [Fact]
    public async Task El_totp_usa_una_clave_cifrada_con_datos_asociados_completos()
    {
        var institucion = Guid.NewGuid();
        using var ambito = Abrir(institucion);
        await CrearAsync(ambito, "15151515", "totp@ejemplo.pe");
        var usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        var usuario = await BuscarPorDniAsync(ambito, "15151515");
        Assert.NotNull(usuario);

        Assert.True((await usuarios.ResetAuthenticatorKeyAsync(usuario)).Succeeded);
        var clave = await usuarios.GetAuthenticatorKeyAsync(usuario);
        Assert.False(string.IsNullOrEmpty(clave));

        var codigo = CalcularTotp(clave, DateTimeOffset.UtcNow);
        Assert.True(await usuarios.VerifyTwoFactorTokenAsync(usuario, TokenOptions.DefaultAuthenticatorProvider, codigo));
        Assert.False(await usuarios.VerifyTwoFactorTokenAsync(usuario, TokenOptions.DefaultAuthenticatorProvider, "000000"));

        // En la base: la clave está en clave_autenticador, cifrada, y no se guarda en la tabla de tokens de Identity.
        var fila = await LeerFilaCrudaAsync(usuario.Id);
        Assert.NotNull(fila.ClaveAutenticador);
        Assert.False(Contiene(fila.ClaveAutenticador, clave));
        Assert.Equal(0, await ContarAsync($"SELECT count(*) FROM \"AspNetUserTokens\" WHERE \"UserId\" = '{usuario.Id}' AND \"Name\" = 'AuthenticatorKey'"));

        // Solo descifra con los datos asociados exactos: institución, tabla, columna y fila.
        var protector = ambito.ServiceProvider.GetRequiredService<ProtectorDeDatos>();
        Assert.Equal(clave, protector.Descifrar(fila.ClaveAutenticador, "usuarios", "clave_autenticador", usuario.Id));
        Assert.ThrowsAny<CryptographicException>(() => protector.Descifrar(fila.ClaveAutenticador, "usuarios", "clave_autenticador", Guid.NewGuid()));
        Assert.ThrowsAny<CryptographicException>(() => protector.Descifrar(fila.ClaveAutenticador, "usuarios", "dni", usuario.Id));
        Assert.ThrowsAny<CryptographicException>(() => protector.Descifrar(fila.ClaveAutenticador, "otra_tabla", "clave_autenticador", usuario.Id));
    }

    [Fact]
    public async Task Los_codigos_de_recuperacion_son_de_un_solo_uso_y_en_la_base_no_hay_codigos_legibles_ni_descifrables()
    {
        using var ambito = Abrir(Guid.NewGuid());
        await CrearAsync(ambito, "17171717", "codigos@ejemplo.pe");
        var usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        var usuario = await BuscarPorDniAsync(ambito, "17171717");
        Assert.NotNull(usuario);

        var codigos = (await usuarios.GenerateNewTwoFactorRecoveryCodesAsync(usuario, 10))?.ToList();
        Assert.NotNull(codigos);
        Assert.Equal(10, codigos.Count);

        Assert.True((await usuarios.RedeemTwoFactorRecoveryCodeAsync(usuario, codigos[0])).Succeeded);
        Assert.False((await usuarios.RedeemTwoFactorRecoveryCodeAsync(usuario, codigos[0])).Succeeded);
        Assert.True((await usuarios.RedeemTwoFactorRecoveryCodeAsync(usuario, codigos[1])).Succeeded);
        Assert.False((await usuarios.RedeemTwoFactorRecoveryCodeAsync(usuario, "codigo-inventado")).Succeeded);

        var almacenados = await LeerValoresDeTokensCrudosAsync(usuario.Id);
        Assert.NotEmpty(almacenados);
        var protector = ambito.ServiceProvider.GetRequiredService<ProtectorDeDatos>();
        var entradas = 0;
        foreach (var valor in almacenados)
        {
            foreach (var codigo in codigos)
            {
                Assert.DoesNotContain(codigo, valor, StringComparison.OrdinalIgnoreCase);
            }

            foreach (var entrada in valor.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                entradas++;
                // Cada entrada es un índice HMAC de 32 bytes: no es un sobre cifrado y no se puede descifrar.
                Assert.Equal(32, Base64Url.DecodeFromChars(entrada).Length);
                Assert.ThrowsAny<CryptographicException>(
                    () => protector.Descifrar(Base64Url.DecodeFromChars(entrada), "AspNetUserTokens", "Value", usuario.Id));
            }
        }

        Assert.Equal(8, entradas); // 10 códigos menos los 2 canjeados
    }

    // ---------- Aislamiento criptográfico ----------

    [Fact]
    public async Task Un_valor_cifrado_de_una_institucion_no_se_descifra_con_la_clave_de_otra()
    {
        var institucionA = Guid.NewGuid();
        Guid id;
        using (var ambito = Abrir(institucionA))
        {
            id = (await CrearAsync(ambito, "16161616", "aislada@ejemplo.pe")).Id;
        }

        using var otro = Abrir(Guid.NewGuid());
        var contexto = otro.ServiceProvider.GetRequiredService<IdentidadDbContext>();
        var excepcion = await Record.ExceptionAsync(
            () => contexto.Users.AsNoTracking().FirstAsync(u => u.Id == id, TestContext.Current.CancellationToken));

        Assert.NotNull(excepcion);
        Assert.True(TieneCausa<CryptographicException>(excepcion), excepcion.ToString());
    }

    [Fact]
    public async Task Un_valor_cifrado_copiado_a_otra_fila_de_la_misma_institucion_no_descifra()
    {
        var institucion = Guid.NewGuid();
        Guid primero;
        Guid segundo;
        Guid tercero;
        using (var ambito = Abrir(institucion))
        {
            primero = (await CrearAsync(ambito, "21212121", "p1@ejemplo.pe")).Id;
            segundo = (await CrearAsync(ambito, "22222222", "p2@ejemplo.pe")).Id;
            tercero = (await CrearAsync(ambito, "23232323", "p3@ejemplo.pe")).Id;
        }

        // Otra fila, misma columna.
        await EjecutarAsync(
            "UPDATE \"AspNetUsers\" SET dni = (SELECT dni FROM \"AspNetUsers\" WHERE \"Id\" = @origen) WHERE \"Id\" = @destino",
            ("origen", primero), ("destino", segundo));
        // Misma fila, otra columna.
        await EjecutarAsync(
            "UPDATE \"AspNetUsers\" SET celular = dni WHERE \"Id\" = @destino", ("destino", tercero));

        foreach (var id in new List<Guid> { segundo, tercero })
        {
            using var ambito = Abrir(institucion);
            var contexto = ambito.ServiceProvider.GetRequiredService<IdentidadDbContext>();
            var excepcion = await Record.ExceptionAsync(
                () => contexto.Users.AsNoTracking().FirstAsync(u => u.Id == id, TestContext.Current.CancellationToken));
            Assert.NotNull(excepcion);
            Assert.True(TieneCausa<CryptographicException>(excepcion), excepcion.ToString());
        }

        // La fila original, sin tocar, sigue descifrando.
        using var intacta = Abrir(institucion);
        var original = await intacta.ServiceProvider.GetRequiredService<IdentidadDbContext>().Users
            .AsNoTracking().FirstAsync(u => u.Id == primero, TestContext.Current.CancellationToken);
        Assert.Equal("21212121", original.Dni);
    }

    [Fact]
    public async Task Un_valor_cifrado_copiado_a_otra_institucion_no_descifra()
    {
        var institucionA = Guid.NewGuid();
        var institucionB = Guid.NewGuid();
        Guid deA;
        Guid deB;
        using (var ambito = Abrir(institucionA))
        {
            deA = (await CrearAsync(ambito, "24242424", "a@ejemplo.pe")).Id;
        }

        using (var ambito = Abrir(institucionB))
        {
            deB = (await CrearAsync(ambito, "25252525", "b@ejemplo.pe")).Id;
        }

        await EjecutarAsync(
            "UPDATE \"AspNetUsers\" SET dni = (SELECT dni FROM \"AspNetUsers\" WHERE \"Id\" = @origen) WHERE \"Id\" = @destino",
            ("origen", deA), ("destino", deB));

        using var lectura = Abrir(institucionB);
        var contexto = lectura.ServiceProvider.GetRequiredService<IdentidadDbContext>();
        var excepcion = await Record.ExceptionAsync(
            () => contexto.Users.AsNoTracking().FirstAsync(u => u.Id == deB, TestContext.Current.CancellationToken));
        Assert.NotNull(excepcion);
        Assert.True(TieneCausa<CryptographicException>(excepcion), excepcion.ToString());
    }

    [Fact]
    public async Task Sin_institucion_fijada_ni_ambito_de_plataforma_todo_falla_cerrado()
    {
        Guid id;
        using (var ambito = Abrir(Guid.NewGuid()))
        {
            id = (await CrearAsync(ambito, "26262626", "cerrado@ejemplo.pe")).Id;
        }

        using var sinContexto = _servicios.CreateScope();
        var proveedor = sinContexto.ServiceProvider;

        var indice = Assert.Throws<InvalidOperationException>(() => proveedor.GetRequiredService<FabricaDeUsuarios>().IndiceDeDni("26262626"));
        Assert.Contains(ErrorSinContexto, indice.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => proveedor.GetRequiredService<CalculadorDeIndiceCiego>().DeCorreo("a@b.pe"));
        Assert.Throws<InvalidOperationException>(() => proveedor.GetRequiredService<ProtectorDeDatos>().Cifrar("x", "usuarios", "dni", id));

        // Leer filas existentes tampoco usa ninguna clave por defecto.
        var contexto = proveedor.GetRequiredService<IdentidadDbContext>();
        var lectura = await Record.ExceptionAsync(
            () => contexto.Users.AsNoTracking().FirstAsync(u => u.Id == id, TestContext.Current.CancellationToken));
        Assert.NotNull(lectura);
        Assert.True(TieneCausa<InvalidOperationException>(lectura), lectura.ToString());
        Assert.Contains(ErrorSinContexto, lectura.ToString(), StringComparison.Ordinal);

        // Guardar un usuario sin contexto lanza excepción y no escribe nada.
        var usuarios = proveedor.GetRequiredService<UserManager<Usuario>>();
        var intruso = new Usuario { Id = Guid.CreateVersion7(), UserName = "indice-inventado", Dni = "27272727" };
        var escritura = await Record.ExceptionAsync(() => usuarios.CreateAsync(intruso, ContrasenaDePrueba));
        Assert.NotNull(escritura);
        Assert.Contains(ErrorSinContexto, escritura.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, await ContarAsync($"SELECT count(*) FROM \"AspNetUsers\" WHERE \"Id\" = '{intruso.Id}'"));
    }

    // ---------- Apoyo ----------

    private IServiceScope Abrir(Guid institucion)
    {
        var ambito = _servicios.CreateScope();
        ambito.ServiceProvider.GetRequiredService<ContextoDeInstitucion>().FijarInstitucion(institucion);
        return ambito;
    }

    private IServiceScope AbrirPlataforma()
    {
        var ambito = _servicios.CreateScope();
        ambito.ServiceProvider.GetRequiredService<ContextoDeInstitucion>().FijarPlataforma();
        return ambito;
    }

    private static async Task<(Usuario Usuario, IdentityResult Resultado)> IntentarCrearAsync(IServiceScope ambito, string dni, string correo)
    {
        var fabrica = ambito.ServiceProvider.GetRequiredService<FabricaDeUsuarios>();
        var usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        var usuario = fabrica.Crear(dni, correo, "999888777", "Ana Quispe");
        return (usuario, await usuarios.CreateAsync(usuario, ContrasenaDePrueba));
    }

    private static async Task<Usuario> CrearAsync(IServiceScope ambito, string dni, string correo)
    {
        var (usuario, resultado) = await IntentarCrearAsync(ambito, dni, correo);
        Assert.True(resultado.Succeeded, Describir(resultado));
        return usuario;
    }

    private static Task<Usuario?> BuscarPorDniAsync(IServiceScope ambito, string dni)
    {
        var indice = ambito.ServiceProvider.GetRequiredService<FabricaDeUsuarios>().IndiceDeDni(dni);
        return ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>().FindByNameAsync(indice);
    }

    private static bool TieneCausa<T>(Exception excepcion) where T : Exception
    {
        for (var actual = excepcion; actual is not null; actual = actual.InnerException)
        {
            if (actual is T)
            {
                return true;
            }
        }

        return false;
    }

    private static string Describir(IdentityResult resultado)
        => string.Join("; ", resultado.Errors.Select(e => $"{e.Code}: {e.Description}"));

    private static void Informar(string mensaje)
        => TestContext.Current.TestOutputHelper?.WriteLine("[T026] " + mensaje);

    private static bool Contiene(byte[] datos, string texto)
        => datos.AsSpan().IndexOf(Encoding.UTF8.GetBytes(texto)) >= 0;

    private sealed record FilaCruda(
        string DniIdx, string HashDeContrasena, byte[]? ClaveAutenticador, Dictionary<string, byte[]> Cifrados);

    private async Task<FilaCruda> LeerFilaCrudaAsync(Guid id)
    {
        await using var conexion = new NpgsqlConnection(_cadenaDeConexion);
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using var comando = new NpgsqlCommand(
            "SELECT dni_idx, \"PasswordHash\", clave_autenticador, dni, correo, celular, nombres FROM \"AspNetUsers\" WHERE \"Id\" = @id",
            conexion);
        comando.Parameters.AddWithValue("id", id);
        await using var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        Assert.True(await lector.ReadAsync(TestContext.Current.CancellationToken));
        return new FilaCruda(
            lector.GetString(0),
            lector.GetString(1),
            lector.IsDBNull(2) ? null : lector.GetFieldValue<byte[]>(2),
            new Dictionary<string, byte[]>
            {
                ["dni"] = lector.GetFieldValue<byte[]>(3),
                ["correo"] = lector.GetFieldValue<byte[]>(4),
                ["celular"] = lector.GetFieldValue<byte[]>(5),
                ["nombres"] = lector.GetFieldValue<byte[]>(6),
            });
    }

    private async Task<List<string>> LeerValoresDeTokensCrudosAsync(Guid usuarioId)
    {
        await using var conexion = new NpgsqlConnection(_cadenaDeConexion);
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using var comando = new NpgsqlCommand(
            "SELECT \"Value\" FROM \"AspNetUserTokens\" WHERE \"UserId\" = @id", conexion);
        comando.Parameters.AddWithValue("id", usuarioId);
        await using var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var valores = new List<string>();
        while (await lector.ReadAsync(TestContext.Current.CancellationToken))
        {
            valores.Add(lector.GetString(0));
        }

        return valores;
    }

    private async Task<long> ContarAsync(string sql)
    {
        await using var conexion = new NpgsqlConnection(_cadenaDeConexion);
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using var comando = new NpgsqlCommand(sql, conexion);
        return (long)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    private async Task EjecutarAsync(string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var conexion = new NpgsqlConnection(_cadenaDeConexion);
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using var comando = new NpgsqlCommand(sql, conexion);
        foreach (var (nombre, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nombre, valor);
        }

        Assert.Equal(1, await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>TOTP de RFC 6238 (HMAC-SHA1, 30 segundos, 6 dígitos) para validar el proveedor de Identity.</summary>
    private static string CalcularTotp(string claveBase32, DateTimeOffset instante)
    {
        var clave = DecodificarBase32(claveBase32);
        var contador = instante.ToUnixTimeSeconds() / 30;
        var bytes = new byte[8];
        for (var i = 7; i >= 0; i--)
        {
            bytes[i] = (byte)(contador & 0xFF);
            contador >>= 8;
        }

#pragma warning disable CA5350 // RFC 6238 y las aplicaciones autenticadoras exigen HMAC-SHA1 para el TOTP; solo se usa para validar a Identity.
        var hash = HMACSHA1.HashData(clave, bytes);
#pragma warning restore CA5350
        var desplazamiento = hash[^1] & 0x0F;
        var numero = ((hash[desplazamiento] & 0x7F) << 24) | (hash[desplazamiento + 1] << 16)
                     | (hash[desplazamiento + 2] << 8) | hash[desplazamiento + 3];
        return (numero % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
    }

    private static byte[] DecodificarBase32(string texto)
    {
        const string Alfabeto = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var resultado = new List<byte>();
        var buffer = 0;
        var bits = 0;
        foreach (var caracter in texto.TrimEnd('=').ToUpperInvariant())
        {
            buffer = (buffer << 5) | Alfabeto.IndexOf(caracter, StringComparison.Ordinal);
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                resultado.Add((byte)((buffer >> bits) & 0xFF));
            }
        }

        return [.. resultado];
    }
}
