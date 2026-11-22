using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.PocIdentidad;

/// <summary>
/// Prueba de concepto de R-04 (T026) con PostgreSQL real: Identity con campos personales cifrados (AES-256-GCM),
/// índices ciegos HMAC-SHA256 por institución, DNI como nombre de usuario, índices únicos compuestos y parciales,
/// contraseña, bloqueo, TOTP y códigos de recuperación. La clave maestra se genera al azar en cada ejecución y
/// vive solo en memoria (<see cref="ProveedorDeClavesEnMemoria"/>).
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class PocIdentidadTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string ContrasenaDePrueba = "frase-larga-de-prueba-2026";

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
        coleccion.AddDbContext<IdentidadDbContext>(o => o.UseNpgsql(_cadenaDeConexion));
        coleccion.AddIdentityCore<Usuario>(o =>
            {
                o.Stores.ProtectPersonalData = true;
                o.User.RequireUniqueEmail = true;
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
            .AddDefaultTokenProviders()
            .AddPersonalDataProtection<ProtectorDeCampos, LlaveroDeClaves>();
        coleccion.AddSingleton<ILookupNormalizer, NormalizadorCiego>();
        _servicios = coleccion.BuildServiceProvider();

        InstitucionAmbiental.Establecer(Guid.NewGuid());
        using var ambito = _servicios.CreateScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<IdentidadDbContext>();
        await contexto.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _servicios.DisposeAsync();
        InstitucionAmbiental.Establecer(null);
    }

    [Fact]
    public async Task El_alta_cifra_los_campos_personales_y_guarda_solo_indices_ciegos()
    {
        var institucion = Guid.NewGuid();
        InstitucionAmbiental.Establecer(institucion);
        using var ambito = _servicios.CreateScope();
        var usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>();

        var cronometro = Stopwatch.StartNew();
        var resultado = await CrearAsync(usuarios, institucion, "45678901", "ana.quispe@ejemplo.pe");
        cronometro.Stop();
        Assert.True(resultado.Succeeded, Describir(resultado));
        Informar($"Alta de usuario (hash de contraseña + cifrado + inserción): {cronometro.ElapsedMilliseconds} ms");

        var fila = await LeerFilaCrudaAsync(institucion);
        Assert.DoesNotContain("45678901", fila.NombreDeUsuario, StringComparison.Ordinal);
        Assert.DoesNotContain("ana.quispe", fila.Correo, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("999888777", fila.Celular, StringComparison.Ordinal);
        Assert.DoesNotContain("Ana", fila.Nombres, StringComparison.Ordinal);
        Assert.DoesNotContain("45678901", fila.NombreNormalizado, StringComparison.Ordinal);
        Assert.DoesNotContain("ana.quispe", fila.CorreoNormalizado, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(ContrasenaDePrueba, fila.HashDeContrasena);
        Assert.DoesNotContain(ContrasenaDePrueba, fila.HashDeContrasena, StringComparison.Ordinal);

        var normalizador = ambito.ServiceProvider.GetRequiredService<ILookupNormalizer>();
        Assert.Equal(fila.NombreNormalizado, normalizador.NormalizeName("45678901"));
        var leido = await usuarios.FindByNameAsync("45678901");
        Assert.NotNull(leido);
        Assert.Equal("45678901", leido.UserName);
        Assert.Equal("ana.quispe@ejemplo.pe", leido.Email);
        Assert.Equal("999888777", leido.PhoneNumber);
        Assert.Equal("Ana Quispe", leido.Nombres);
    }

    [Fact]
    public async Task La_busqueda_por_dni_y_por_correo_funciona_dentro_de_la_institucion_y_no_cruza_a_otra()
    {
        var institucionA = Guid.NewGuid();
        var institucionB = Guid.NewGuid();
        using var ambito = _servicios.CreateScope();
        var usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>();

        // El mismo DNI y el mismo correo existen en dos instituciones, con cuentas independientes (FR-011).
        InstitucionAmbiental.Establecer(institucionA);
        Assert.True((await CrearAsync(usuarios, institucionA, "11112222", "comun@ejemplo.pe")).Succeeded);
        InstitucionAmbiental.Establecer(institucionB);
        Assert.True((await CrearAsync(usuarios, institucionB, "11112222", "comun@ejemplo.pe")).Succeeded);

        InstitucionAmbiental.Establecer(institucionA);
        var cronometro = Stopwatch.StartNew();
        const int Repeticiones = 25;
        Usuario? deA = null;
        for (var i = 0; i < Repeticiones; i++)
        {
            deA = await usuarios.FindByNameAsync("11112222");
        }

        cronometro.Stop();
        Informar($"Búsqueda por DNI con descifrado: {cronometro.Elapsed.TotalMilliseconds / Repeticiones:F1} ms promedio ({Repeticiones} búsquedas)");

        Assert.NotNull(deA);
        Assert.Equal(institucionA, deA.InstitucionId);
        Assert.NotNull(await usuarios.FindByEmailAsync("COMUN@ejemplo.pe"));

        InstitucionAmbiental.Establecer(institucionB);
        var deB = await usuarios.FindByNameAsync("11112222");
        Assert.NotNull(deB);
        Assert.Equal(institucionB, deB.InstitucionId);
        Assert.NotEqual(deA.Id, deB.Id);

        // Un DNI que solo existe en A no se encuentra desde B.
        InstitucionAmbiental.Establecer(institucionA);
        Assert.True((await CrearAsync(usuarios, institucionA, "33334444", "solo.a@ejemplo.pe")).Succeeded);
        InstitucionAmbiental.Establecer(institucionB);
        Assert.Null(await usuarios.FindByNameAsync("33334444"));
    }

    [Fact]
    public async Task Un_dni_o_correo_repetido_en_la_misma_institucion_se_rechaza_en_identity_y_en_la_base()
    {
        var institucion = Guid.NewGuid();
        InstitucionAmbiental.Establecer(institucion);
        using var ambito = _servicios.CreateScope();
        var usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        Assert.True((await CrearAsync(usuarios, institucion, "55556666", "uno@ejemplo.pe")).Succeeded);

        var repetido = await CrearAsync(usuarios, institucion, "55556666", "otro@ejemplo.pe");
        Assert.False(repetido.Succeeded);
        Assert.Contains(repetido.Errors, e => e.Code == nameof(IdentityErrorDescriber.DuplicateUserName));

        var correoRepetido = await CrearAsync(usuarios, institucion, "77778888", "uno@ejemplo.pe");
        Assert.False(correoRepetido.Succeeded);
        Assert.Contains(correoRepetido.Errors, e => e.Code == nameof(IdentityErrorDescriber.DuplicateEmail));

        // Sin pasar por el validador de Identity, el índice único compuesto lo impide igualmente.
        var contexto = ambito.ServiceProvider.GetRequiredService<IdentidadDbContext>();
        var normalizador = ambito.ServiceProvider.GetRequiredService<ILookupNormalizer>();
        contexto.Users.Add(UsuarioCrudo(institucion, "55556666", "tercero@ejemplo.pe", normalizador));
        var excepcion = await Assert.ThrowsAsync<DbUpdateException>(
            () => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));
        Assert.Contains("ux_usuarios_institucion_dni", excepcion.InnerException?.Message ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Las_cuentas_sin_institucion_usan_indices_parciales_propios()
    {
        InstitucionAmbiental.Establecer(null);
        using var ambito = _servicios.CreateScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<IdentidadDbContext>();
        var normalizador = ambito.ServiceProvider.GetRequiredService<ILookupNormalizer>();

        contexto.Users.Add(UsuarioCrudo(null, "90000001", "super1@ejemplo.pe", normalizador));
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);

        // PostgreSQL trata los nulos como distintos: sin el índice parcial este duplicado entraría.
        contexto.Users.Add(UsuarioCrudo(null, "90000001", "super2@ejemplo.pe", normalizador));
        var excepcion = await Assert.ThrowsAsync<DbUpdateException>(
            () => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));
        Assert.Contains("ux_usuarios_plataforma_dni", excepcion.InnerException?.Message ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task La_contrasena_se_verifica_con_el_hasher_de_identity()
    {
        var institucion = Guid.NewGuid();
        InstitucionAmbiental.Establecer(institucion);
        using var ambito = _servicios.CreateScope();
        var usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        Assert.True((await CrearAsync(usuarios, institucion, "12121212", "clave@ejemplo.pe")).Succeeded);
        var usuario = await usuarios.FindByNameAsync("12121212");
        Assert.NotNull(usuario);

        var cronometro = Stopwatch.StartNew();
        Assert.True(await usuarios.CheckPasswordAsync(usuario, ContrasenaDePrueba));
        cronometro.Stop();
        Informar($"Verificación de contraseña (PBKDF2 de Identity): {cronometro.ElapsedMilliseconds} ms");
        Assert.False(await usuarios.CheckPasswordAsync(usuario, "otra-frase-incorrecta"));

        var corta = await usuarios.CreateAsync(
            new Usuario { UserName = "13131313", Email = "corta@ejemplo.pe", InstitucionId = institucion }, "corta");
        Assert.False(corta.Succeeded);
    }

    [Fact]
    public async Task Cinco_intentos_fallidos_bloquean_la_cuenta_por_quince_minutos()
    {
        var institucion = Guid.NewGuid();
        InstitucionAmbiental.Establecer(institucion);
        using var ambito = _servicios.CreateScope();
        var usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        Assert.True((await CrearAsync(usuarios, institucion, "14141414", "bloqueo@ejemplo.pe")).Succeeded);
        var usuario = await usuarios.FindByNameAsync("14141414");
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
        var restante = hasta.Value - DateTimeOffset.UtcNow;
        Assert.InRange(restante, TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15));
    }

    [Fact]
    public async Task El_totp_y_los_codigos_de_recuperacion_funcionan_y_se_guardan_cifrados()
    {
        var institucion = Guid.NewGuid();
        InstitucionAmbiental.Establecer(institucion);
        using var ambito = _servicios.CreateScope();
        var usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        Assert.True((await CrearAsync(usuarios, institucion, "15151515", "totp@ejemplo.pe")).Succeeded);
        var usuario = await usuarios.FindByNameAsync("15151515");
        Assert.NotNull(usuario);

        Assert.True((await usuarios.ResetAuthenticatorKeyAsync(usuario)).Succeeded);
        var clave = await usuarios.GetAuthenticatorKeyAsync(usuario);
        Assert.False(string.IsNullOrEmpty(clave));

        var codigo = CalcularTotp(clave, DateTimeOffset.UtcNow);
        Assert.True(await usuarios.VerifyTwoFactorTokenAsync(usuario, TokenOptions.DefaultAuthenticatorProvider, codigo));
        Assert.False(await usuarios.VerifyTwoFactorTokenAsync(usuario, TokenOptions.DefaultAuthenticatorProvider, "000000"));

        var codigos = (await usuarios.GenerateNewTwoFactorRecoveryCodesAsync(usuario, 10))?.ToList();
        Assert.NotNull(codigos);
        Assert.Equal(10, codigos.Count);

        var primero = codigos[0];
        Assert.True((await usuarios.RedeemTwoFactorRecoveryCodeAsync(usuario, primero)).Succeeded);
        Assert.False((await usuarios.RedeemTwoFactorRecoveryCodeAsync(usuario, primero)).Succeeded);
        Assert.True((await usuarios.RedeemTwoFactorRecoveryCodeAsync(usuario, codigos[1])).Succeeded);

        var valores = await LeerValoresDeTokensCrudosAsync(usuario.Id);
        Assert.NotEmpty(valores);
        foreach (var valor in valores)
        {
            Assert.DoesNotContain(clave, valor, StringComparison.Ordinal);
            Assert.DoesNotContain(codigos[2], valor, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Un_valor_cifrado_de_una_institucion_no_se_descifra_con_la_clave_de_otra()
    {
        var institucionA = Guid.NewGuid();
        var institucionB = Guid.NewGuid();
        InstitucionAmbiental.Establecer(institucionA);
        using var ambito = _servicios.CreateScope();
        var usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        Assert.True((await CrearAsync(usuarios, institucionA, "16161616", "aislada@ejemplo.pe")).Succeeded);
        var usuario = await usuarios.FindByNameAsync("16161616");
        Assert.NotNull(usuario);

        InstitucionAmbiental.Establecer(institucionB);
        using var otroAmbito = _servicios.CreateScope();
        var contexto = otroAmbito.ServiceProvider.GetRequiredService<IdentidadDbContext>();
        var excepcion = await Record.ExceptionAsync(
            () => contexto.Users.AsNoTracking().FirstAsync(u => u.Id == usuario.Id, TestContext.Current.CancellationToken));

        Assert.NotNull(excepcion);
        Assert.True(TieneCausa<CryptographicException>(excepcion), excepcion.ToString());
    }

    private static Task<IdentityResult> CrearAsync(UserManager<Usuario> usuarios, Guid institucion, string dni, string correo)
        => usuarios.CreateAsync(
            new Usuario
            {
                UserName = dni,
                Email = correo,
                PhoneNumber = "999888777",
                Nombres = "Ana Quispe",
                InstitucionId = institucion,
            },
            ContrasenaDePrueba);

    private static Usuario UsuarioCrudo(Guid? institucion, string dni, string correo, ILookupNormalizer normalizador)
        => new()
        {
            Id = Guid.NewGuid(),
            UserName = dni,
            NormalizedUserName = normalizador.NormalizeName(dni),
            Email = correo,
            NormalizedEmail = normalizador.NormalizeEmail(correo),
            InstitucionId = institucion,
            SecurityStamp = Guid.NewGuid().ToString("N"),
        };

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

    private sealed record FilaCruda(
        string NombreDeUsuario, string NombreNormalizado, string Correo, string CorreoNormalizado,
        string Celular, string Nombres, string HashDeContrasena);

    private async Task<FilaCruda> LeerFilaCrudaAsync(Guid institucion)
    {
        await using var conexion = new NpgsqlConnection(_cadenaDeConexion);
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        await using var comando = new NpgsqlCommand(
            """
            SELECT "UserName", "NormalizedUserName", "Email", "NormalizedEmail", "PhoneNumber", "Nombres", "PasswordHash"
            FROM "AspNetUsers" WHERE "InstitucionId" = @id
            """, conexion);
        comando.Parameters.AddWithValue("id", institucion);
        await using var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        Assert.True(await lector.ReadAsync(TestContext.Current.CancellationToken));
        return new FilaCruda(
            lector.GetString(0), lector.GetString(1), lector.GetString(2), lector.GetString(3),
            lector.GetString(4), lector.GetString(5), lector.GetString(6));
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
