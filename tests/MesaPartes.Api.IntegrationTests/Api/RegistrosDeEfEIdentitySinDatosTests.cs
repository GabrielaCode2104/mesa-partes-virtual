using System.Security.Cryptography;
using System.Text;
using MesaPartes.Api.IntegrationTests.Aislamiento;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Identidad;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MesaPartes.Api.IntegrationTests.Api;

/// <summary>
/// T068, criterio 9 de la puerta de decisión T027 (P018, R-20, RNF-12): los registros de EF Core y de Identity, capturados
/// con el nivel más detallado (<c>Trace</c>), no contienen los valores de DNI, correo, celular, nombres, contraseña,
/// clave del autenticador ni códigos de recuperación de prueba, ni al crear, leer, bloquear y duplicar usuarios ni en las
/// excepciones. La prueba de control activa el registro de datos sensibles de EF Core para demostrar que la captura sí ve
/// los parámetros: sin ella, la ausencia de datos podría deberse a una captura ciega.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class RegistrosDeEfEIdentitySinDatosTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Dni = "45678912";
    private const string Correo = "rosa.quispe@ejemplo.pe";
    private const string Celular = "987654321";
    private const string Nombres = "Rosa Quispe Mamani";
    private const string Contrasena = "frase-larga-de-prueba-2026";

    private static readonly InterceptorDeConexion InterceptorDeConexionCompartido = new();
    private static readonly InterceptorDeCifradoDeColumnas InterceptorDeCifrado = new();
    private static readonly InterceptorDeIndicesCiegos InterceptorDeIndices = new();

    private readonly string _nombreBase = "t068_" + Guid.NewGuid().ToString("N")[..16];
    private readonly Guid _institucion = Guid.CreateVersion7();
    private readonly RelojSimulado _reloj = new();
    private ProveedorDeClavesDeInstitucion _proveedor = null!;

    public async ValueTask InitializeAsync()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        await EsquemaInicial.PrepararAsync(postgres, _nombreBase, cancelacion);
        await postgres.EjecutarEnBaseAsync(
            _nombreBase,
            $"""
            INSERT INTO instituciones (id, nombre, tipo, subdominio, estado, color_institucional, creada_en, actualizada_en)
            VALUES ('{_institucion}', 'Institución de registros', 'publica', 'registros-sin-datos', 'activa', '#1F3A5F', now(), now());
            """,
            cancelacion);

        var opcionesDeClaves = new DbContextOptionsBuilder<ClavesDbContext>()
            .UseNpgsql(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Cifrado))
            .Options;
        _proveedor = new ProveedorDeClavesDeInstitucion(
            new RepositorioDeClaves(new PooledDbContextFactory<ClavesDbContext>(opcionesDeClaves)),
            new EnvolturaLocalDeClaveMaestra(RandomNumberGenerator.GetBytes(32)),
            _reloj);
    }

    public async ValueTask DisposeAsync() => await postgres.EliminarBaseAsync(_nombreBase);

    [Fact]
    public async Task Los_registros_de_EF_Core_e_Identity_no_contienen_datos_personales_ni_secretos()
    {
        var captura = new RegistrosCapturados();
        await using var servicios = Construir(captura, datosSensibles: false);
        var secretos = await EjercitarAsync(servicios);

        var texto = captura.Texto();
        Assert.True(captura.Cantidad > 20, $"La captura parece ciega: solo {captura.Cantidad} registros.");
        Assert.Contains("INSERT INTO usuarios", texto, StringComparison.Ordinal); // EF Core sí registró los comandos
        foreach (var (nombre, valor) in new[]
                 {
                     ("DNI", Dni), ("correo", Correo), ("celular", Celular), ("nombres", Nombres), ("contraseña", Contrasena),
                     ("clave del autenticador", secretos.ClaveDelAutenticador), ("código de recuperación", secretos.CodigoDeRecuperacion),
                 })
        {
            Assert.False(texto.Contains(valor, StringComparison.OrdinalIgnoreCase), $"Los registros contienen {nombre}.");
        }
    }

    [Fact]
    public async Task Control_con_el_registro_de_datos_sensibles_de_EF_Core_la_captura_si_ve_los_parametros()
    {
        var captura = new RegistrosCapturados();
        await using var servicios = Construir(captura, datosSensibles: true);
        await using var ambito = servicios.CreateAsyncScope();
        var indices = ambito.ServiceProvider.GetRequiredService<CalculadorDeIndiceCiego>();
        var usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>();

        var indiceDelDni = indices.DeDni(Dni);
        (await usuarios.CreateAsync(NuevoUsuario(indices), Contrasena)).ThrowIfFailed();

        Assert.Contains(indiceDelDni, captura.Texto(), StringComparison.Ordinal);
    }

    // ---------- Apoyo ----------

    private sealed record Secretos(string ClaveDelAutenticador, string CodigoDeRecuperacion);

    /// <summary>Recorre las operaciones de Identity y de EF Core que tocan datos personales, incluidos los errores.</summary>
    private async Task<Secretos> EjercitarAsync(ServiceProvider servicios)
    {
        string clave;
        string codigo;
        await using (var ambito = servicios.CreateAsyncScope())
        {
            var indices = ambito.ServiceProvider.GetRequiredService<CalculadorDeIndiceCiego>();
            var usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
            var usuario = NuevoUsuario(indices);

            // Alta, con la contraseña y su validación.
            (await usuarios.CreateAsync(usuario, Contrasena)).ThrowIfFailed();

            // Lectura por el índice del DNI y comprobación de contraseña correcta e incorrecta.
            var leido = await usuarios.FindByNameAsync(indices.DeDni(Dni));
            Assert.NotNull(leido);
            Assert.Equal(Dni, leido.Dni);
            Assert.True(await usuarios.CheckPasswordAsync(leido, Contrasena));
            Assert.False(await usuarios.CheckPasswordAsync(leido, Contrasena + "x"));

            // Segundo factor: clave del autenticador y códigos de recuperación.
            (await usuarios.ResetAuthenticatorKeyAsync(leido)).ThrowIfFailed();
            clave = (await usuarios.GetAuthenticatorKeyAsync(leido))!;
            var codigos = (await usuarios.GenerateNewTwoFactorRecoveryCodesAsync(leido, 3))!.ToList();
            codigo = codigos[0];

            // Bloqueo por intentos fallidos.
            for (var i = 0; i < 5; i++)
            {
                (await usuarios.AccessFailedAsync(leido)).ThrowIfFailed();
            }

            Assert.True(await usuarios.IsLockedOutAsync(leido));

            // Contraseña débil y usuario duplicado: errores de validación de Identity.
            var debil = NuevoUsuario(indices, otroDni: "11112222", otroCorreo: "otro@ejemplo.pe");
            Assert.False((await usuarios.CreateAsync(debil, "corta")).Succeeded);
            Assert.False((await usuarios.CreateAsync(NuevoUsuario(indices), Contrasena)).Succeeded);
        }

        // Una violación de la restricción única que llega hasta la base: la excepción de EF Core y de PostgreSQL.
        await using (var ambito = servicios.CreateAsyncScope())
        {
            var indices = ambito.ServiceProvider.GetRequiredService<CalculadorDeIndiceCiego>();
            var contexto = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
            contexto.Add(NuevoUsuario(indices));
            await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));
        }

        return new Secretos(clave, codigo);
    }

    private Usuario NuevoUsuario(CalculadorDeIndiceCiego indices, string otroDni = Dni, string otroCorreo = Correo) => new()
    {
        Id = Guid.CreateVersion7(),
        InstitucionId = _institucion,
        UserName = indices.DeDni(otroDni),
        CorreoIdx = indices.DeCorreo(otroCorreo),
        Dni = otroDni,
        Correo = otroCorreo,
        Celular = Celular,
        Nombres = Nombres,
        CreadoEn = _reloj.AhoraUtc,
        SecurityStamp = Guid.NewGuid().ToString("N"),
    };

    private ServiceProvider Construir(RegistrosCapturados captura, bool datosSensibles)
    {
        var contexto = new ContextoDeInstitucion();
        contexto.FijarInstitucion(_institucion);

        var servicios = new ServiceCollection();
        servicios.AddLogging(registro => registro.AddProvider(captura).SetMinimumLevel(LogLevel.Trace));
        servicios.AddDataProtection();
        servicios.AddSingleton(_proveedor);
        servicios.AddSingleton<IProveedorDeClaves>(_proveedor);
        servicios.AddSingleton<IReloj>(_reloj);
        servicios.AddSingleton(contexto);
        servicios.AddSingleton<IContextoDeInstitucion>(contexto);
        servicios.AddScoped<ProtectorDeDatos>();
        servicios.AddScoped<IProtectorDeDatos>(p => p.GetRequiredService<ProtectorDeDatos>());
        servicios.AddScoped<CalculadorDeIndiceCiego>();
        servicios.AddDbContext<MesaPartesDbContext>(opciones => opciones
            .UseNpgsql(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Aplicacion))
            .EnableSensitiveDataLogging(datosSensibles)
            .AddInterceptors(InterceptorDeConexionCompartido, InterceptorDeCifrado, InterceptorDeIndices));
        servicios.AddIdentityCore<Usuario>(o =>
            {
                o.User.RequireUniqueEmail = false;
                o.User.AllowedUserNameCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
                o.Password.RequiredLength = 12;
                o.Password.RequireDigit = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Lockout.MaxFailedAccessAttempts = 5;
            })
            .AddEntityFrameworkStores<MesaPartesDbContext>()
            .AddUserStore<AlmacenDeUsuarios<MesaPartesDbContext>>()
            .AddDefaultTokenProviders();
        servicios.AddScoped<ILookupNormalizer, NormalizadorSinCambios>();
        return servicios.BuildServiceProvider();
    }

    /// <summary>Proveedor de registros que conserva todo lo que se registra: mensaje, valores estructurados y excepción.</summary>
    private sealed class RegistrosCapturados : ILoggerProvider
    {
        private readonly List<string> _entradas = [];
        private readonly Lock _candado = new();

        public int Cantidad
        {
            get
            {
                lock (_candado)
                {
                    return _entradas.Count;
                }
            }
        }

        public string Texto()
        {
            lock (_candado)
            {
                return string.Join('\n', _entradas);
            }
        }

        public ILogger CreateLogger(string categoryName) => new Capturador(this, categoryName);

        public void Dispose()
        {
        }

        private void Agregar(string entrada)
        {
            lock (_candado)
            {
                _entradas.Add(entrada);
            }
        }

        private sealed class Capturador(RegistrosCapturados dueno, string categoria) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                var texto = new StringBuilder().Append(categoria).Append(": ").Append(formatter(state, exception));
                if (state is IEnumerable<KeyValuePair<string, object?>> valores)
                {
                    foreach (var (clave, valor) in valores)
                    {
                        texto.Append(' ').Append(clave).Append('=').Append(valor);
                    }
                }

                if (exception is not null)
                {
                    texto.Append(' ').Append(exception);
                }

                dueno.Agregar(texto.ToString());
            }
        }
    }
}

internal static class ResultadoDeIdentityExtensiones
{
    public static void ThrowIfFailed(this IdentityResult resultado)
    {
        if (!resultado.Succeeded)
        {
            throw new InvalidOperationException(
                "Identity falló: " + string.Join("; ", resultado.Errors.Select(e => e.Code)));
        }
    }
}
