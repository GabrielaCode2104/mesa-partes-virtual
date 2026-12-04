using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.Controladores;
using MesaPartes.Api.IntegrationTests.Aislamiento;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Compartido;
using MesaPartes.Application.Cuenta;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Cache;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Identidad;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Autenticacion;

/// <summary>
/// T062 (FR-018, FR-021 a FR-023, FR-043, SC-005) con PostgreSQL real y la migración real: inicio de sesión con DNI y
/// contraseña con mensaje genérico, bloqueo, paso al segundo factor, configuración del autenticador, confirmación con
/// entrega única de 10 códigos de recuperación, rechazo del reuso de TOTP y sesión que solo permite configurar el segundo
/// factor. Incluye la cobertura de la prueba de concepto de T026 (criterios 1 a 8) sobre <c>MesaPartesDbContext</c> y los
/// interceptores de T043, para que T063 pueda retirarla. Fallan hasta que T063 cree la autenticación base.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed partial class AutenticacionBaseTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Contrasena = "frase-larga-de-prueba-2026";
    private const string DireccionIp = "203.0.113.45";

    private static readonly InterceptorDeConexion InterceptorDeConexionCompartido = new();
    private static readonly InterceptorDeCifradoDeColumnas InterceptorDeCifrado = new();
    private static readonly InterceptorDeIndicesCiegos InterceptorDeIndices = new();

    private readonly string _nombreBase = "t062_" + Guid.NewGuid().ToString("N")[..16];
    private readonly Guid _institucionA = Guid.CreateVersion7();
    private readonly Guid _institucionB = Guid.CreateVersion7();
    private readonly RelojSimulado _reloj = new(new DateTimeOffset(2026, 12, 1, 12, 0, 5, TimeSpan.Zero));
    private readonly byte[] _claveDeHuella = RandomNumberGenerator.GetBytes(32);
    private WebApplication _aplicacion = null!;
    private HttpClient _cliente = null!;

    public async ValueTask InitializeAsync()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        await EsquemaInicial.PrepararAsync(postgres, _nombreBase, cancelacion);
        await postgres.EjecutarEnBaseAsync(
            _nombreBase,
            $"""
            INSERT INTO instituciones (id, nombre, tipo, subdominio, estado, color_institucional, creada_en, actualizada_en)
            VALUES ('{_institucionA}', 'Institución A', 'publica', 'auth-a', 'activa', '#1F3A5F', now(), now()),
                   ('{_institucionB}', 'Institución B', 'publica', 'auth-b', 'activa', '#1F3A5F', now(), now());
            """,
            cancelacion);

        var opcionesDeClaves = new DbContextOptionsBuilder<ClavesDbContext>()
            .UseNpgsql(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Cifrado))
            .Options;
        var claves = new ProveedorDeClavesDeInstitucion(
            new RepositorioDeClaves(new PooledDbContextFactory<ClavesDbContext>(opcionesDeClaves)),
            new EnvolturaLocalDeClaveMaestra(RandomNumberGenerator.GetBytes(32)),
            _reloj);

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddLogging();
        builder.Services.AddDataProtection();
        builder.Services.AddSingleton<IReloj>(_reloj);
        builder.Services.AddSingleton<IProveedorDeClaves>(claves);
        builder.Services.AddScoped<ContextoDeInstitucion>();
        builder.Services.AddScoped<IContextoDeInstitucion>(p => p.GetRequiredService<ContextoDeInstitucion>());
        builder.Services.AddScoped<ProtectorDeDatos>();
        builder.Services.AddScoped<IProtectorDeDatos>(p => p.GetRequiredService<ProtectorDeDatos>());
        builder.Services.AddScoped<CalculadorDeIndiceCiego>();
        builder.Services.AddDbContext<MesaPartesDbContext>(opciones => opciones
            .UseNpgsql(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Aplicacion))
            .AddInterceptors(InterceptorDeConexionCompartido, InterceptorDeCifrado, InterceptorDeIndices));
        builder.Services.AddSingleton(new HuellaDeOrigen(_claveDeHuella));
        builder.Services.AddScoped<IRegistroDeAuditoria, RegistroDeAuditoria>();
        builder.Services.AgregarCacheDeInstitucion(null, "pruebas");
        var opciones = new SeguridadOptions();
        builder.Services.AgregarSesiones(opciones);
        builder.Services.AgregarIdentidad(opciones);
        builder.Services.AgregarAutenticacionPorSesion();
        builder.Services.AddControllers().AddApplicationPart(typeof(AutenticacionController).Assembly);

        _aplicacion = builder.Build();
        _aplicacion.Use(async (contexto, siguiente) =>
        {
            var ambito = contexto.RequestServices.GetRequiredService<ContextoDeInstitucion>();
            var valor = contexto.Request.Headers["X-Test-Institucion"].ToString();
            if (valor == "plataforma")
            {
                ambito.FijarPlataforma();
            }
            else
            {
                ambito.FijarInstitucion(Guid.Parse(valor));
            }

            await siguiente(contexto);
        });
        _aplicacion.UseAuthentication();
        _aplicacion.UsarProteccionCsrf();
        _aplicacion.UseAuthorization();
        _aplicacion.MapControllers();
        await _aplicacion.StartAsync(cancelacion);
        _cliente = _aplicacion.GetTestClient();
    }

    public async ValueTask DisposeAsync()
    {
        _cliente.Dispose();
        await _aplicacion.DisposeAsync();
        await postgres.EliminarBaseAsync(_nombreBase);
    }

    // ---------- inicio de sesión ----------

    [Fact]
    public async Task Un_administrado_sin_segundo_factor_inicia_sesion_con_dni_y_contrasena_y_la_sesion_queda_activa()
    {
        var usuario = await CrearUsuarioAsync(_institucionA, "40000001");

        var inicio = await IniciarAsync(_institucionA, "40000001");

        Assert.True(inicio.EsExito, inicio.Error?.Codigo);
        Assert.Equal(EstadosDeSesion.Activa, inicio.Valor.Estado);
        Assert.Equal(Roles.Administrado, inicio.Valor.Rol);
        Assert.Equal(usuario.Id, inicio.Valor.UsuarioId);
        await using var ambito = Abrir(_institucionA);
        var sesion = await ambito.ServiceProvider.GetRequiredService<ISesiones>().ValidarAsync(inicio.Valor.Sesion.Cookie, TestContext.Current.CancellationToken);
        Assert.True(sesion.EsExito);
    }

    [Fact]
    public async Task Con_el_segundo_factor_activo_la_sesion_queda_pendiente_de_ese_paso()
    {
        await CrearUsuarioAsync(_institucionA, "40000002", conSegundoFactor: true);

        var inicio = await IniciarAsync(_institucionA, "40000002");

        Assert.Equal(EstadosDeSesion.PendienteSegundoFactor, inicio.Valor.Estado);
    }

    [Fact]
    public async Task El_superadministrador_sin_segundo_factor_solo_puede_configurarlo_y_su_acceso_es_la_plataforma()
    {
        await CrearUsuarioAsync(null, "40000003", superadministrador: true);

        var inicio = await IniciarAsync(null, "40000003");

        Assert.Equal(EstadosDeSesion.PendienteConfigurar, inicio.Valor.Estado);
        Assert.Equal(Roles.Superadministrador, inicio.Valor.Rol);
        // FR-043: desde el subdominio de una institución el superadministrador no inicia sesión.
        var desdeUnaInstitucion = await IniciarAsync(_institucionA, "40000003");
        Assert.Equal("credenciales_invalidas", desdeUnaInstitucion.Error!.Codigo);
    }

    [Fact]
    public async Task El_error_es_generico_para_un_dni_inexistente_y_para_una_contrasena_incorrecta()
    {
        await CrearUsuarioAsync(_institucionA, "40000004");

        var inexistente = await IniciarAsync(_institucionA, "49999999");
        var incorrecta = await IniciarAsync(_institucionA, "40000004", "otra-frase-incorrecta");

        Assert.Equal("credenciales_invalidas", inexistente.Error!.Codigo);
        Assert.Equal(inexistente.Error.Codigo, incorrecta.Error!.Codigo);
        Assert.Equal(inexistente.Error.Mensaje, incorrecta.Error.Mensaje);
        Assert.Equal(inexistente.Error.Tipo, incorrecta.Error.Tipo);
    }

    [Fact]
    public async Task Un_usuario_dado_de_baja_no_inicia_sesion()
    {
        await CrearUsuarioAsync(_institucionA, "40000005", baja: true);

        Assert.Equal("credenciales_invalidas", (await IniciarAsync(_institucionA, "40000005")).Error!.Codigo);
    }

    [Fact]
    public async Task El_mismo_dni_en_otra_institucion_es_otra_cuenta_y_no_se_cruza()
    {
        await CrearUsuarioAsync(_institucionA, "40000006");

        Assert.Equal("credenciales_invalidas", (await IniciarAsync(_institucionB, "40000006")).Error!.Codigo);
    }

    [Fact]
    public async Task Cinco_intentos_fallidos_bloquean_la_cuenta_15_minutos_aunque_luego_se_use_la_contrasena_correcta()
    {
        await CrearUsuarioAsync(_institucionA, "40000007");

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal("credenciales_invalidas", (await IniciarAsync(_institucionA, "40000007", "otra-frase-incorrecta")).Error!.Codigo);
        }

        var bloqueada = await IniciarAsync(_institucionA, "40000007");
        Assert.Equal("cuenta_bloqueada", bloqueada.Error!.Codigo);
        Assert.Equal(TipoDeError.Bloqueado, bloqueada.Error.Tipo);
        Assert.Equal(1, await ContarAsync(
            "SELECT count(*) FROM usuarios WHERE bloqueado_hasta > now() + interval '14 minutes' AND bloqueado_hasta <= now() + interval '15 minutes 5 seconds'"));
    }

    [Fact]
    public async Task Un_inicio_correcto_reinicia_el_contador_de_intentos()
    {
        await CrearUsuarioAsync(_institucionA, "40000008");
        for (var i = 0; i < 3; i++)
        {
            await IniciarAsync(_institucionA, "40000008", "otra-frase-incorrecta");
        }

        Assert.True((await IniciarAsync(_institucionA, "40000008")).EsExito);

        Assert.Equal(1, await ContarAsync("SELECT count(*) FROM usuarios WHERE intentos_fallidos = 0 AND bloqueado_hasta IS NULL AND es_superadministrador = false AND dni_idx IS NOT NULL AND id IN (SELECT usuario_id FROM sesiones)"));
    }

    [Fact]
    public async Task Cada_intento_deja_un_evento_de_auditoria_sin_datos_personales_ni_la_ip()
    {
        await CrearUsuarioAsync(_institucionA, "40000009");
        await IniciarAsync(_institucionA, "40000009", "otra-frase-incorrecta");
        await IniciarAsync(_institucionA, "40000009");

        await using var conexion = await AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand(
            "SELECT string_agg(a::text, ' ') FROM auditoria a WHERE institucion_id = @i", conexion);
        comando.Parameters.AddWithValue("i", _institucionA);
        var filas = (string)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
        Assert.Contains("sesion.fallida", filas, StringComparison.Ordinal);
        Assert.Contains("sesion.iniciada", filas, StringComparison.Ordinal);
        Assert.DoesNotContain("40000009", filas, StringComparison.Ordinal);
        Assert.DoesNotContain(DireccionIp, filas, StringComparison.Ordinal);
        Assert.DoesNotContain(Contrasena, filas, StringComparison.Ordinal);
    }

    // ---------- segundo factor al iniciar sesión ----------

    [Fact]
    public async Task Un_codigo_correcto_de_la_aplicacion_autenticadora_activa_la_sesion()
    {
        var usuario = await CrearUsuarioAsync(_institucionA, "40000010", conSegundoFactor: true);
        var inicio = (await IniciarAsync(_institucionA, "40000010")).Valor;

        var resultado = await VerificarSegundoFactorAsync(_institucionA, inicio, Totp(usuario.Clave, _reloj.AhoraUtc));

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        Assert.Equal(EstadosDeSesion.Activa, await EstadoDeLaSesionAsync(inicio.Sesion.SesionId));
    }

    [Fact]
    public async Task Un_codigo_incorrecto_se_rechaza_y_la_sesion_sigue_pendiente()
    {
        var usuario = await CrearUsuarioAsync(_institucionA, "40000011", conSegundoFactor: true);
        var inicio = (await IniciarAsync(_institucionA, "40000011")).Valor;
        var correcto = Totp(usuario.Clave, _reloj.AhoraUtc);
        var incorrecto = correcto == "000000" ? "000001" : "000000";

        var resultado = await VerificarSegundoFactorAsync(_institucionA, inicio, incorrecto);

        Assert.Equal("codigo_invalido", resultado.Error!.Codigo);
        Assert.Equal(EstadosDeSesion.PendienteSegundoFactor, await EstadoDeLaSesionAsync(inicio.Sesion.SesionId));
    }

    [Fact]
    public async Task El_mismo_codigo_no_se_acepta_dos_veces_ni_uno_de_un_paso_anterior_al_ultimo_aceptado()
    {
        var usuario = await CrearUsuarioAsync(_institucionA, "40000012", conSegundoFactor: true);
        var primera = (await IniciarAsync(_institucionA, "40000012")).Valor;
        var codigo = Totp(usuario.Clave, _reloj.AhoraUtc);
        var delPasoAnterior = Totp(usuario.Clave, _reloj.AhoraUtc.AddSeconds(-30));

        Assert.True((await VerificarSegundoFactorAsync(_institucionA, primera, codigo)).EsExito);

        // Otra sesión pendiente del mismo usuario, en la misma ventana: el mismo código y el del paso anterior se rechazan.
        var segunda = (await IniciarAsync(_institucionA, "40000012")).Valor;
        Assert.Equal("codigo_invalido", (await VerificarSegundoFactorAsync(_institucionA, segunda, codigo)).Error!.Codigo);
        Assert.Equal("codigo_invalido", (await VerificarSegundoFactorAsync(_institucionA, segunda, delPasoAnterior)).Error!.Codigo);

        // Un código del paso siguiente sí vale.
        _reloj.Avanzar(TimeSpan.FromSeconds(30));
        Assert.True((await VerificarSegundoFactorAsync(_institucionA, segunda, Totp(usuario.Clave, _reloj.AhoraUtc))).EsExito);
    }

    [Fact]
    public async Task Un_codigo_de_recuperacion_inicia_la_sesion_pide_configurar_de_nuevo_y_no_se_puede_reusar()
    {
        var usuario = await CrearUsuarioAsync(_institucionA, "40000013", conSegundoFactor: true);
        var inicio = (await IniciarAsync(_institucionA, "40000013")).Valor;
        var codigo = usuario.CodigosDeRecuperacion[0];

        var resultado = await UsarCodigoDeRecuperacionAsync(_institucionA, inicio, codigo.ToLowerInvariant().Replace("-", " ", StringComparison.Ordinal));

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        Assert.Equal(EstadosDeSesion.PendienteConfigurar, await EstadoDeLaSesionAsync(inicio.Sesion.SesionId));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM usuarios WHERE id = '{usuario.Id}' AND segundo_factor_activo = false"));

        var otra = (await IniciarAsync(_institucionA, "40000013")).Valor;
        Assert.Equal(EstadosDeSesion.Activa, otra.Estado); // un administrado sin segundo factor activo entra directo (FR-022)
        Assert.Equal("codigo_invalido", (await UsarCodigoDeRecuperacionAsync(_institucionA, otra, codigo)).Error!.Codigo);
    }

    [Fact]
    public async Task Al_usar_un_codigo_de_recuperacion_se_revocan_las_demas_sesiones_del_usuario_y_no_las_de_otros()
    {
        var usuario = await CrearUsuarioAsync(_institucionA, "40000015", conSegundoFactor: true);
        var otroUsuario = await CrearUsuarioAsync(_institucionA, "40000016");
        var actual = (await IniciarAsync(_institucionA, "40000015")).Valor;
        var otraSesion = (await IniciarAsync(_institucionA, "40000015")).Valor;
        var deOtro = (await IniciarAsync(_institucionA, "40000016")).Valor;

        var resultado = await UsarCodigoDeRecuperacionAsync(_institucionA, actual, usuario.CodigosDeRecuperacion[0]);

        Assert.True(resultado.EsExito, resultado.Error?.Codigo);
        Assert.Equal(EstadosDeSesion.PendienteConfigurar, await EstadoDeLaSesionAsync(actual.Sesion.SesionId));
        Assert.Equal(EstadosDeSesion.Revocada, await EstadoDeLaSesionAsync(otraSesion.Sesion.SesionId));
        Assert.Equal(EstadosDeSesion.Activa, await EstadoDeLaSesionAsync(deOtro.Sesion.SesionId));
        await using var ambito = Abrir(_institucionA);
        var sesiones = ambito.ServiceProvider.GetRequiredService<ISesiones>();
        Assert.True((await sesiones.ValidarAsync(actual.Sesion.Cookie, TestContext.Current.CancellationToken)).EsExito);
        Assert.True((await sesiones.ValidarAsync(otraSesion.Sesion.Cookie, TestContext.Current.CancellationToken)).EsFallo);
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM sesiones WHERE id = '{otraSesion.Sesion.SesionId}' AND motivo_revocacion = 'codigo_de_recuperacion'"));
        Assert.NotEqual(otroUsuario.Id, usuario.Id);
    }

    [Fact]
    public async Task Un_codigo_de_recuperacion_inventado_se_rechaza()
    {
        await CrearUsuarioAsync(_institucionA, "40000014", conSegundoFactor: true);
        var inicio = (await IniciarAsync(_institucionA, "40000014")).Valor;

        Assert.Equal("codigo_invalido", (await UsarCodigoDeRecuperacionAsync(_institucionA, inicio, "AAAAAAAA-AAAAAAAA")).Error!.Codigo);
        Assert.Equal(EstadosDeSesion.PendienteSegundoFactor, await EstadoDeLaSesionAsync(inicio.Sesion.SesionId));
    }

    // ---------- configuración del segundo factor ----------

    [Fact]
    public async Task La_configuracion_entrega_la_clave_manual_y_el_uri_otpauth_con_el_correo_como_cuenta_y_sin_el_DNI()
    {
        var usuario = await CrearUsuarioAsync(_institucionA, "40000015", correo: "rosa.quispe@ejemplo.pe");

        var configuracion = await IniciarConfiguracionAsync(_institucionA, usuario.Id);

        Assert.True(configuracion.EsExito);
        var clave = Regex.Replace(configuracion.Valor.ClaveManual, @"\s", string.Empty);
        Assert.Matches("^[A-Z2-7]{32}$", clave);
        var uri = new Uri(configuracion.Valor.UriOtpauth);
        Assert.Equal("otpauth", uri.Scheme);
        Assert.Equal("totp", uri.Host);
        Assert.Contains($"secret={clave}", configuracion.Valor.UriOtpauth, StringComparison.Ordinal);
        Assert.Contains("issuer=", configuracion.Valor.UriOtpauth, StringComparison.Ordinal);
        Assert.Contains("digits=6", configuracion.Valor.UriOtpauth, StringComparison.Ordinal);
        Assert.Contains("period=30", configuracion.Valor.UriOtpauth, StringComparison.Ordinal);
        // T148 (FR-023, P063): la cuenta se identifica con el correo de la persona; el DNI nunca forma parte del URI.
        Assert.DoesNotContain("40000015", configuracion.Valor.UriOtpauth, StringComparison.Ordinal);
        Assert.EndsWith(":rosa.quispe@ejemplo.pe", Uri.UnescapeDataString(uri.AbsolutePath), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Confirmar_con_el_codigo_correcto_activa_el_segundo_factor_y_entrega_10_codigos_de_recuperacion_una_sola_vez()
    {
        var usuario = await CrearUsuarioAsync(_institucionA, "40000016");
        var configuracion = (await IniciarConfiguracionAsync(_institucionA, usuario.Id)).Valor;
        var clave = Regex.Replace(configuracion.ClaveManual, @"\s", string.Empty);

        var confirmacion = await ConfirmarAsync(_institucionA, usuario.Id, null, Totp(clave, _reloj.AhoraUtc));

        Assert.True(confirmacion.EsExito, confirmacion.Error?.Codigo);
        Assert.Equal(10, confirmacion.Valor.Count);
        Assert.Equal(10, confirmacion.Valor.Distinct().Count());
        Assert.All(confirmacion.Valor, c => Assert.Matches("^[A-Z2-7]{8}-[A-Z2-7]{8}$", c));
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM usuarios WHERE id = '{usuario.Id}' AND segundo_factor_activo = true"));

        // Los códigos no se vuelven a entregar: configurar de nuevo con el factor activo no está permitido.
        var otra = await IniciarConfiguracionAsync(_institucionA, usuario.Id);
        Assert.Equal("accion_no_permitida", otra.Error!.Codigo);
    }

    [Fact]
    public async Task Confirmar_con_un_codigo_incorrecto_no_activa_el_segundo_factor()
    {
        var usuario = await CrearUsuarioAsync(_institucionA, "40000017");
        var clave = Regex.Replace((await IniciarConfiguracionAsync(_institucionA, usuario.Id)).Valor.ClaveManual, @"\s", string.Empty);
        var correcto = Totp(clave, _reloj.AhoraUtc);

        var resultado = await ConfirmarAsync(_institucionA, usuario.Id, null, correcto == "000000" ? "000001" : "000000");

        Assert.Equal("codigo_invalido", resultado.Error!.Codigo);
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM usuarios WHERE id = '{usuario.Id}' AND segundo_factor_activo = false"));
    }

    [Fact]
    public async Task Confirmar_desde_una_sesion_pendiente_de_configurar_la_activa()
    {
        var usuario = await CrearUsuarioAsync(null, "40000018", superadministrador: true);
        var inicio = (await IniciarAsync(null, "40000018")).Valor;
        var clave = Regex.Replace((await IniciarConfiguracionAsync(null, usuario.Id)).Valor.ClaveManual, @"\s", string.Empty);

        var confirmacion = await ConfirmarAsync(null, usuario.Id, inicio.Sesion.SesionId, Totp(clave, _reloj.AhoraUtc));

        Assert.True(confirmacion.EsExito, confirmacion.Error?.Codigo);
        Assert.Equal(EstadosDeSesion.Activa, await EstadoDeLaSesionAsync(inicio.Sesion.SesionId));
    }

    [Fact]
    public async Task La_clave_del_autenticador_se_guarda_cifrada_con_datos_asociados_completos_y_los_codigos_como_hmac()
    {
        var usuario = await CrearUsuarioAsync(_institucionA, "40000019", conSegundoFactor: true);

        await using var conexion = await AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand("SELECT clave_autenticador FROM usuarios WHERE id = @id", conexion);
        comando.Parameters.AddWithValue("id", usuario.Id);
        var sobre = (byte[])(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
        Assert.False(sobre.AsSpan().IndexOf(Encoding.UTF8.GetBytes(usuario.Clave)) >= 0);

        await using var ambito = Abrir(_institucionA);
        var protector = ambito.ServiceProvider.GetRequiredService<ProtectorDeDatos>();
        Assert.Equal(usuario.Clave, protector.Descifrar(sobre, "usuarios", "clave_autenticador", usuario.Id));
        Assert.ThrowsAny<CryptographicException>(() => protector.Descifrar(sobre, "usuarios", "clave_autenticador", Guid.NewGuid()));
        Assert.ThrowsAny<CryptographicException>(() => protector.Descifrar(sobre, "usuarios", "dni", usuario.Id));

        // Los códigos de recuperación son índices HMAC de 32 bytes: ni legibles ni descifrables.
        await using var tokens = new NpgsqlCommand("SELECT valor FROM tokens_usuario WHERE usuario_id = @id", conexion);
        tokens.Parameters.AddWithValue("id", usuario.Id);
        await using var lector = await tokens.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var entradas = 0;
        while (await lector.ReadAsync(TestContext.Current.CancellationToken))
        {
            var valor = lector.GetString(0);
            foreach (var codigo in usuario.CodigosDeRecuperacion)
            {
                Assert.DoesNotContain(codigo.Replace("-", string.Empty, StringComparison.Ordinal), valor, StringComparison.OrdinalIgnoreCase);
            }

            foreach (var entrada in valor.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                entradas++;
                Assert.Equal(32, Base64Url.DecodeFromChars(entrada).Length);
            }
        }

        Assert.Equal(10, entradas);
    }

    // ---------- contraseña y persistencia (criterios 1 a 8 de T026) ----------

    [Fact]
    public async Task La_contrasena_se_guarda_con_el_hasher_de_Identity_y_se_valida_la_politica()
    {
        var usuario = await CrearUsuarioAsync(_institucionA, "40000020");

        await using var conexion = await AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand("SELECT hash_contrasena FROM usuarios WHERE id = @id", conexion);
        comando.Parameters.AddWithValue("id", usuario.Id);
        var hash = (string)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
        Assert.DoesNotContain(Contrasena, hash, StringComparison.Ordinal);

        await using var ambito = Abrir(_institucionA);
        var usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        var indices = ambito.ServiceProvider.GetRequiredService<CalculadorDeIndiceCiego>();
        var corta = NuevoUsuario(_institucionA, "40000021", indices);
        Assert.False((await usuarios.CreateAsync(corta, "corta")).Succeeded);
        var conElDni = NuevoUsuario(_institucionA, "40000022", indices);
        Assert.Contains((await usuarios.CreateAsync(conElDni, "mi clave 40000022 larga")).Errors, e => e.Code == "contrasena_con_dni");
        var comun = NuevoUsuario(_institucionA, "40000023", indices);
        Assert.Contains((await usuarios.CreateAsync(comun, "1q2w3e4r5t6y")).Errors, e => e.Code == "contrasena_comun");
    }

    [Fact]
    public async Task Los_datos_personales_se_guardan_cifrados_y_se_leen_descifrados_y_se_busca_por_el_indice_del_dni()
    {
        var usuario = await CrearUsuarioAsync(_institucionA, "40000024");

        await using var conexion = await AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand("SELECT dni, correo, celular, nombres, dni_idx FROM usuarios WHERE id = @id", conexion);
        comando.Parameters.AddWithValue("id", usuario.Id);
        await using (var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken))
        {
            Assert.True(await lector.ReadAsync(TestContext.Current.CancellationToken));
            foreach (var (columna, valor) in new[] { (0, "40000024"), (1, "40000024@ejemplo.pe"), (2, "987654321"), (3, "Rosa Quispe") })
            {
                Assert.False(lector.GetFieldValue<byte[]>(columna).AsSpan().IndexOf(Encoding.UTF8.GetBytes(valor)) >= 0);
            }

            Assert.DoesNotContain("40000024", lector.GetString(4), StringComparison.Ordinal);
        }

        await using var ambito = Abrir(_institucionA);
        var indices = ambito.ServiceProvider.GetRequiredService<CalculadorDeIndiceCiego>();
        var leido = await ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>().FindByNameAsync(indices.DeDni("40000024"));
        Assert.NotNull(leido);
        Assert.Equal("40000024", leido.Dni);
        Assert.Equal("40000024@ejemplo.pe", leido.Correo);
        Assert.Equal("987654321", leido.Celular);
        Assert.Equal("Rosa Quispe", leido.Nombres);
        Assert.Null(leido.Email);
        Assert.Null(leido.PhoneNumber);
    }

    [Fact]
    public async Task La_busqueda_no_cruza_instituciones_y_el_mismo_dni_se_repite_solo_entre_instituciones()
    {
        await CrearUsuarioAsync(_institucionA, "40000025");
        await CrearUsuarioAsync(_institucionB, "40000025");

        await using (var ambito = Abrir(_institucionA))
        {
            var indices = ambito.ServiceProvider.GetRequiredService<CalculadorDeIndiceCiego>();
            var usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
            Assert.Equal(_institucionA, (await usuarios.FindByNameAsync(indices.DeDni("40000025")))!.InstitucionId);

            var repetido = NuevoUsuario(_institucionA, "40000025", indices, correo: "otro@ejemplo.pe");
            Assert.Contains((await usuarios.CreateAsync(repetido, Contrasena)).Errors, e => e.Code == nameof(IdentityErrorDescriber.DuplicateUserName));

            var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
            db.Add(NuevoUsuario(_institucionA, "40000025", indices, correo: "tercero@ejemplo.pe"));
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
            Assert.Equal("ux_usuarios_institucion_dni", Assert.IsType<PostgresException>(error.InnerException).ConstraintName);
        }

        await using var enB = Abrir(_institucionB);
        var indiceDeB = enB.ServiceProvider.GetRequiredService<CalculadorDeIndiceCiego>().DeDni("40000025");
        await using var enA = Abrir(_institucionA);
        Assert.NotEqual(enA.ServiceProvider.GetRequiredService<CalculadorDeIndiceCiego>().DeDni("40000025"), indiceDeB);
    }

    [Fact]
    public async Task Un_correo_repetido_en_la_misma_institucion_se_rechaza_por_el_indice_unico()
    {
        await CrearUsuarioAsync(_institucionA, "40000026", correo: "repetido@ejemplo.pe");
        await using var ambito = Abrir(_institucionA);
        var indices = ambito.ServiceProvider.GetRequiredService<CalculadorDeIndiceCiego>();
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();

        db.Add(NuevoUsuario(_institucionA, "40000027", indices, correo: "Repetido@Ejemplo.pe"));

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
        Assert.Equal("ux_usuarios_institucion_correo", Assert.IsType<PostgresException>(error.InnerException).ConstraintName);
    }

    [Fact]
    public async Task Las_cuentas_de_plataforma_tienen_su_propia_clave_de_indice_y_su_indice_unico_parcial()
    {
        await CrearUsuarioAsync(null, "40000028", superadministrador: true);

        await using var ambito = Abrir(null);
        var indices = ambito.ServiceProvider.GetRequiredService<CalculadorDeIndiceCiego>();
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        db.Add(NuevoUsuario(null, "40000028", indices, correo: "otro.super@ejemplo.pe", superadministrador: true));
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
        Assert.Equal("ux_usuarios_plataforma_dni", Assert.IsType<PostgresException>(error.InnerException).ConstraintName);

        await using var deInstitucion = Abrir(_institucionA);
        Assert.NotEqual(indices.DeDni("40000028"), deInstitucion.ServiceProvider.GetRequiredService<CalculadorDeIndiceCiego>().DeDni("40000028"));
    }

    [Fact]
    public async Task Un_valor_cifrado_copiado_a_otra_fila_o_a_otra_institucion_no_se_descifra_y_sin_contexto_todo_falla_cerrado()
    {
        var deA = await CrearUsuarioAsync(_institucionA, "40000029");
        var otroDeA = await CrearUsuarioAsync(_institucionA, "40000030");
        var deB = await CrearUsuarioAsync(_institucionB, "40000031");
        await postgres.EjecutarEnBaseAsync(
            _nombreBase,
            $"""
            UPDATE usuarios SET dni = (SELECT dni FROM usuarios WHERE id = '{deA.Id}') WHERE id = '{otroDeA.Id}';
            UPDATE usuarios SET dni = (SELECT dni FROM usuarios WHERE id = '{deA.Id}') WHERE id = '{deB.Id}';
            """,
            TestContext.Current.CancellationToken);

        await using (var ambito = Abrir(_institucionA))
        {
            var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
            await AfirmarCifradoRoto(() => db.Set<Usuario>().AsNoTracking().FirstAsync(u => u.Id == otroDeA.Id, TestContext.Current.CancellationToken));
        }

        await using (var ambito = Abrir(_institucionB))
        {
            var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
            await AfirmarCifradoRoto(() => db.Set<Usuario>().AsNoTracking().FirstAsync(u => u.Id == deB.Id, TestContext.Current.CancellationToken));
        }

        await using var sinContexto = _aplicacion.Services.CreateAsyncScope();
        var sinFijar = sinContexto.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var excepcion = await Record.ExceptionAsync(() => sinFijar.Set<Usuario>().AsNoTracking().FirstAsync(u => u.Id == deA.Id, TestContext.Current.CancellationToken));
        Assert.NotNull(excepcion);
        Assert.Contains("institución fijada", excepcion.ToString(), StringComparison.Ordinal);
    }

    // ---------- HTTP ----------

    [Fact]
    public async Task Por_HTTP_el_inicio_de_sesion_entrega_la_cookie_y_el_estado_y_el_error_es_generico()
    {
        await CrearUsuarioAsync(_institucionA, "40000040");

        var correcta = await PostAsync("/auth/iniciar-sesion", _institucionA, new { dni = "40000040", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.OK, correcta.StatusCode);
        var cuerpo = await LeerJsonAsync(correcta);
        Assert.Equal("activa", cuerpo.GetProperty("estado").GetString());
        Assert.Equal("administrado", cuerpo.GetProperty("roles")[0].GetString());
        Assert.Contains(correcta.Headers.GetValues("Set-Cookie"), c => c.StartsWith("__Host-mpv_sesion=", StringComparison.Ordinal));

        var incorrecta = await PostAsync("/auth/iniciar-sesion", _institucionA, new { dni = "40000040", contrasena = "otra-frase-incorrecta" });
        var inexistente = await PostAsync("/auth/iniciar-sesion", _institucionA, new { dni = "49999998", contrasena = "otra-frase-incorrecta" });
        Assert.Equal(HttpStatusCode.Unauthorized, incorrecta.StatusCode);
        Assert.Equal(await incorrecta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), await inexistente.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("credenciales_invalidas", (await LeerJsonAsync(incorrecta)).GetProperty("codigo").GetString());
    }

    [Fact]
    public async Task Por_HTTP_una_cuenta_bloqueada_responde_423()
    {
        await CrearUsuarioAsync(_institucionA, "40000041");
        for (var i = 0; i < 5; i++)
        {
            await PostAsync("/auth/iniciar-sesion", _institucionA, new { dni = "40000041", contrasena = "otra-frase-incorrecta" });
        }

        var bloqueada = await PostAsync("/auth/iniciar-sesion", _institucionA, new { dni = "40000041", contrasena = Contrasena });

        Assert.Equal((HttpStatusCode)423, bloqueada.StatusCode);
        Assert.Equal("cuenta_bloqueada", (await LeerJsonAsync(bloqueada)).GetProperty("codigo").GetString());
    }

    [Fact]
    public async Task Por_HTTP_el_flujo_con_segundo_factor_cierra_sesion_y_las_sesiones_pendientes_no_acceden_a_lo_demas()
    {
        var usuario = await CrearUsuarioAsync(_institucionA, "40000042", conSegundoFactor: true);
        var login = await PostAsync("/auth/iniciar-sesion", _institucionA, new { dni = "40000042", contrasena = Contrasena });
        var cookie = CookieDe(login);
        Assert.Equal("pendiente_segundo_factor", (await LeerJsonAsync(login)).GetProperty("estado").GetString());

        // Pendiente: solo sirve para el segundo factor.
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync("/cuenta/segundo-factor", _institucionA, null, cookie)).StatusCode);
        var incorrecto = await PostAsync("/auth/segundo-factor", _institucionA, new { codigo = "000000" == Totp(usuario.Clave, _reloj.AhoraUtc) ? "000001" : "000000" }, cookie);
        Assert.Equal(HttpStatusCode.Unauthorized, incorrecto.StatusCode);
        Assert.Equal("codigo_invalido", (await LeerJsonAsync(incorrecto)).GetProperty("codigo").GetString());

        var correcto = await PostAsync("/auth/segundo-factor", _institucionA, new { codigo = Totp(usuario.Clave, _reloj.AhoraUtc) }, cookie);
        Assert.Equal(HttpStatusCode.OK, correcto.StatusCode);
        Assert.Equal("activa", (await LeerJsonAsync(correcto)).GetProperty("estado").GetString());

        var sesion = await ObtenerAsync("/auth/sesion", _institucionA, cookie);
        Assert.Equal(HttpStatusCode.OK, sesion.StatusCode);
        Assert.Equal("Rosa Quispe", (await LeerJsonAsync(sesion)).GetProperty("nombres").GetString());

        var cierre = await PostAsync("/auth/cerrar-sesion", _institucionA, null, cookie);
        Assert.Equal(HttpStatusCode.NoContent, cierre.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ObtenerAsync("/auth/sesion", _institucionA, cookie)).StatusCode);
    }

    [Fact]
    public async Task Por_HTTP_el_superadministrador_configura_el_segundo_factor_desde_la_sesion_pendiente_y_queda_activa()
    {
        await CrearUsuarioAsync(null, "40000043", superadministrador: true);
        var login = await PostAsync("/auth/iniciar-sesion", null, new { dni = "40000043", contrasena = Contrasena });
        var cookie = CookieDe(login);
        Assert.Equal("pendiente_configurar_segundo_factor", (await LeerJsonAsync(login)).GetProperty("estado").GetString());

        // Solo permite configurar: no hay acceso a lo demás.
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync("/auth/segundo-factor", null, new { codigo = "123456" }, cookie)).StatusCode);

        var configuracion = await LeerJsonAsync(await PostAsync("/cuenta/segundo-factor", null, null, cookie));
        var clave = Regex.Replace(configuracion.GetProperty("claveManual").GetString()!, @"\s", string.Empty);
        Assert.StartsWith("otpauth://totp/", configuracion.GetProperty("uriOtpauth").GetString(), StringComparison.Ordinal);

        var confirmacion = await PostAsync("/cuenta/segundo-factor/confirmar", null, new { codigo = Totp(clave, _reloj.AhoraUtc) }, cookie);
        Assert.Equal(HttpStatusCode.OK, confirmacion.StatusCode);
        Assert.Equal(10, (await LeerJsonAsync(confirmacion)).GetProperty("codigosRecuperacion").GetArrayLength());
        Assert.Equal("activa", (await LeerJsonAsync(await ObtenerAsync("/auth/sesion", null, cookie))).GetProperty("estado").GetString());
    }

    // ---------- Apoyo ----------

    private sealed record UsuarioDePrueba(Guid Id, string Clave, IReadOnlyList<string> CodigosDeRecuperacion);

    private AsyncServiceScope Abrir(Guid? institucion)
    {
        var ambito = _aplicacion.Services.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoDeInstitucion>();
        if (institucion is { } id)
        {
            contexto.FijarInstitucion(id);
        }
        else
        {
            contexto.FijarPlataforma();
        }

        return ambito;
    }

    private static Usuario NuevoUsuario(
        Guid? institucion, string dni, CalculadorDeIndiceCiego indices, string? correo = null, bool superadministrador = false) => new()
    {
        Id = Guid.CreateVersion7(),
        InstitucionId = institucion,
        UserName = indices.DeDni(dni),
        CorreoIdx = indices.DeCorreo(correo ?? $"{dni}@ejemplo.pe"),
        Dni = dni,
        Correo = correo ?? $"{dni}@ejemplo.pe",
        Celular = "987654321",
        Nombres = "Rosa Quispe",
        EsSuperadministrador = superadministrador,
        CorreoVerificado = true,
        CelularVerificado = true,
        CreadoEn = DateTimeOffset.UtcNow,
    };

    private async Task<UsuarioDePrueba> CrearUsuarioAsync(
        Guid? institucion, string dni, string contrasena = Contrasena, bool conSegundoFactor = false, bool baja = false,
        bool superadministrador = false, string? correo = null)
    {
        await using var ambito = Abrir(institucion);
        var indices = ambito.ServiceProvider.GetRequiredService<CalculadorDeIndiceCiego>();
        var usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        var usuario = NuevoUsuario(institucion, dni, indices, correo, superadministrador);
        if (baja)
        {
            usuario.Estado = Usuario.EstadoDeBaja;
        }

        var creado = await usuarios.CreateAsync(usuario, contrasena);
        Assert.True(creado.Succeeded, string.Join(", ", creado.Errors.Select(e => e.Code)));

        var clave = string.Empty;
        IReadOnlyList<string> codigos = [];
        if (conSegundoFactor)
        {
            Assert.True((await usuarios.ResetAuthenticatorKeyAsync(usuario)).Succeeded);
            clave = (await usuarios.GetAuthenticatorKeyAsync(usuario))!;
            codigos = CodigosDeRecuperacion.Generar();
            await ambito.ServiceProvider.GetRequiredService<AlmacenDeUsuarios<MesaPartesDbContext>>()
                .ReplaceCodesAsync(usuario, codigos, TestContext.Current.CancellationToken);
            await usuarios.SetTwoFactorEnabledAsync(usuario, true);
            await ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>().SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        return new UsuarioDePrueba(usuario.Id, clave, codigos);
    }

    private async Task<Resultado<InicioDeSesion>> IniciarAsync(Guid? institucion, string dni, string contrasena = Contrasena)
    {
        await using var ambito = Abrir(institucion);
        return await ambito.ServiceProvider.GetRequiredService<IAutenticacion>()
            .IniciarSesionAsync(dni, contrasena, DireccionIp, TestContext.Current.CancellationToken);
    }

    private async Task<Resultado> VerificarSegundoFactorAsync(Guid? institucion, InicioDeSesion inicio, string codigo)
    {
        await using var ambito = Abrir(institucion);
        return await ambito.ServiceProvider.GetRequiredService<IAutenticacion>()
            .VerificarSegundoFactorAsync(inicio.Sesion.SesionId, inicio.UsuarioId, codigo, DireccionIp, TestContext.Current.CancellationToken);
    }

    private async Task<Resultado> UsarCodigoDeRecuperacionAsync(Guid? institucion, InicioDeSesion inicio, string codigo)
    {
        await using var ambito = Abrir(institucion);
        return await ambito.ServiceProvider.GetRequiredService<IAutenticacion>()
            .UsarCodigoDeRecuperacionAsync(inicio.Sesion.SesionId, inicio.UsuarioId, codigo, DireccionIp, TestContext.Current.CancellationToken);
    }

    private async Task<Resultado<ConfiguracionDeSegundoFactor>> IniciarConfiguracionAsync(Guid? institucion, Guid usuarioId)
    {
        await using var ambito = Abrir(institucion);
        return await ambito.ServiceProvider.GetRequiredService<ISegundoFactorDeCuenta>()
            .IniciarConfiguracionAsync(usuarioId, TestContext.Current.CancellationToken);
    }

    private async Task<Resultado<IReadOnlyList<string>>> ConfirmarAsync(Guid? institucion, Guid usuarioId, Guid? sesionId, string codigo)
    {
        await using var ambito = Abrir(institucion);
        return await ambito.ServiceProvider.GetRequiredService<ISegundoFactorDeCuenta>()
            .ConfirmarAsync(usuarioId, sesionId, codigo, DireccionIp, TestContext.Current.CancellationToken);
    }

    private async Task<string> EstadoDeLaSesionAsync(Guid sesionId)
    {
        await using var conexion = await AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand("SELECT estado FROM sesiones WHERE id = @id", conexion);
        comando.Parameters.AddWithValue("id", sesionId);
        return (string)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    private static async Task AfirmarCifradoRoto(Func<Task> lectura)
    {
        var excepcion = await Record.ExceptionAsync(lectura);
        Assert.NotNull(excepcion);
        for (var actual = excepcion; actual is not null; actual = actual.InnerException)
        {
            if (actual is CryptographicException)
            {
                return;
            }
        }

        Assert.Fail("No se produjo una CryptographicException: " + excepcion);
    }

    private async Task<HttpResponseMessage> PostAsync(string ruta, Guid? institucion, object? cuerpo, string? cookie = null)
    {
        using var solicitud = new HttpRequestMessage(HttpMethod.Post, ruta);
        solicitud.Headers.Add("X-Test-Institucion", institucion?.ToString() ?? "plataforma");
        solicitud.Headers.Add("X-Requested-With", "mpv");
        if (cookie is not null)
        {
            solicitud.Headers.Add("Cookie", $"{CookieDeSesion.Nombre}={cookie}");
        }

        if (cuerpo is not null)
        {
            solicitud.Content = JsonContent.Create(cuerpo);
        }

        return await _cliente.SendAsync(solicitud, TestContext.Current.CancellationToken);
    }

    private async Task<HttpResponseMessage> ObtenerAsync(string ruta, Guid? institucion, string cookie)
    {
        using var solicitud = new HttpRequestMessage(HttpMethod.Get, ruta);
        solicitud.Headers.Add("X-Test-Institucion", institucion?.ToString() ?? "plataforma");
        solicitud.Headers.Add("Cookie", $"{CookieDeSesion.Nombre}={cookie}");
        return await _cliente.SendAsync(solicitud, TestContext.Current.CancellationToken);
    }

    private static string CookieDe(HttpResponseMessage respuesta)
    {
        var cookie = respuesta.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(CookieDeSesion.Nombre, StringComparison.Ordinal));
        var valor = cookie[(CookieDeSesion.Nombre.Length + 1)..];
        return valor[..valor.IndexOf(';', StringComparison.Ordinal)];
    }

    private static async Task<JsonElement> LeerJsonAsync(HttpResponseMessage respuesta)
    {
        using var documento = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return documento.RootElement.Clone();
    }

    private async Task<NpgsqlConnection> AbrirComoPropietarioAsync()
    {
        var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Propietario));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        return conexion;
    }

    private async Task<long> ContarAsync(string sql)
    {
        await using var conexion = await AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand(sql, conexion);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture);
    }

    /// <summary>TOTP de RFC 6238 (HMAC-SHA1, 30 s, 6 dígitos) calculado de forma independiente de la implementación.</summary>
    private static string Totp(string claveBase32, DateTimeOffset instante)
    {
        var clave = DecodificarBase32(claveBase32);
        var contador = instante.ToUnixTimeSeconds() / 30;
        var bytes = new byte[8];
        for (var i = 7; i >= 0; i--)
        {
            bytes[i] = (byte)(contador & 0xFF);
            contador >>= 8;
        }

#pragma warning disable CA5350 // RFC 6238 y las aplicaciones autenticadoras exigen HMAC-SHA1 para el TOTP.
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
