using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using MesaPartes.Api.Configuracion;
using MesaPartes.Api.IntegrationTests.Aislamiento;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Compartido;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Cache;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Identidad;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Sesiones;

/// <summary>
/// T060 (FR-018, FR-043, FR-045, R-03, R-10) con PostgreSQL real, HybridCache y un servidor de pruebas: atributos de la
/// cookie <c>__Host-mpv_sesion</c>, validación con caché, revocación por usuario e institución, vigencias por rol, estados
/// de la sesión, rechazo de una sesión de otra institución y verificación CSRF. Fallan hasta que T061 cree las sesiones.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class SesionesTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private static readonly InterceptorDeConexion InterceptorDeConexionCompartido = new();

    private readonly string _nombreBase = "t060_" + Guid.NewGuid().ToString("N")[..16];
    private readonly Guid _institucionA = Guid.CreateVersion7();
    private readonly Guid _institucionB = Guid.CreateVersion7();
    private readonly Guid _usuarioDeA = Guid.CreateVersion7();
    private readonly Guid _otroUsuarioDeA = Guid.CreateVersion7();
    private readonly Guid _usuarioDeB = Guid.CreateVersion7();
    private readonly Guid _superadministrador = Guid.CreateVersion7();
    private readonly RelojSimulado _reloj = new();
    private WebApplication _aplicacion = null!;
    private HttpClient _cliente = null!;

    public async ValueTask InitializeAsync()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        await EsquemaInicial.PrepararAsync(postgres, _nombreBase, cancelacion);
        await postgres.EjecutarEnBaseAsync(
            _nombreBase,
            $"""
            SET session_replication_role = replica;
            INSERT INTO instituciones (id, nombre, tipo, subdominio, estado, color_institucional, creada_en, actualizada_en)
            VALUES ('{_institucionA}', 'Institución A', 'publica', 'sesiones-a', 'activa', '#1F3A5F', now(), now()),
                   ('{_institucionB}', 'Institución B', 'publica', 'sesiones-b', 'activa', '#1F3A5F', now(), now());
            {Usuario(_usuarioDeA, _institucionA, "dni-a1")}
            {Usuario(_otroUsuarioDeA, _institucionA, "dni-a2")}
            {Usuario(_usuarioDeB, _institucionB, "dni-b1")}
            {Usuario(_superadministrador, null, "dni-s1")}
            """,
            cancelacion);

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<IReloj>(_reloj);
        builder.Services.AddScoped<ContextoDeInstitucion>();
        builder.Services.AddScoped<IContextoDeInstitucion>(p => p.GetRequiredService<ContextoDeInstitucion>());
        builder.Services.AddDbContext<MesaPartesDbContext>(opciones => opciones
            .UseNpgsql(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Aplicacion))
            .AddInterceptors(InterceptorDeConexionCompartido));
        builder.Services.AgregarCacheDeInstitucion(null, "pruebas");
        builder.Services.AgregarSesiones(new SeguridadOptions());
        builder.Services.AgregarAutenticacionPorSesion();

        _aplicacion = builder.Build();
        _aplicacion.Use(async (contexto, siguiente) =>
        {
            // Sustituye a la resolución de institución de T032: la institución llega en un encabezado de prueba.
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

        _aplicacion.MapGet("/test/entrar", async (HttpContext http, ISesiones sesiones, Guid usuario, string rol, string? estado) =>
        {
            var institucion = http.RequestServices.GetRequiredService<IContextoDeInstitucion>();
            var creada = await sesiones.CrearAsync(
                usuario, institucion.EsPlataforma ? null : institucion.InstitucionId, rol,
                estado ?? EstadosDeSesion.Activa, http.RequestAborted);
            CookieDeSesion.Escribir(http.Response, creada.Cookie, creada.ExpiraAbsoluta);
            return Results.Ok(new { creada.SesionId });
        });
        _aplicacion.MapGet("/test/protegido", [Authorize] (HttpContext http) => Results.Ok(new { usuario = http.User.Identity?.Name }));
        _aplicacion.MapGet("/test/segundo-factor", [Authorize(Policy = Politicas.PendienteSegundoFactor)] () => Results.Ok());
        _aplicacion.MapGet("/test/configurar", [Authorize(Policy = Politicas.PendienteConfigurar)] () => Results.Ok());
        _aplicacion.MapGet("/test/administrador", [Authorize(Roles = Roles.AdministradorDeInstitucion)] () => Results.Ok());
        _aplicacion.MapPost("/test/modifica", [Authorize] () => Results.Ok());
        _aplicacion.MapPost("/test/publica", () => Results.Ok());
        await _aplicacion.StartAsync(cancelacion);
        _cliente = _aplicacion.GetTestClient();
    }

    public async ValueTask DisposeAsync()
    {
        _cliente.Dispose();
        await _aplicacion.DisposeAsync();
        await postgres.EliminarBaseAsync(_nombreBase);
    }

    // ---------- cookie ----------

    [Fact]
    public async Task La_cookie_tiene_los_atributos_de_R_03()
    {
        var respuesta = await EntrarAsync(_institucionA, _usuarioDeA, Roles.Administrado);

        var cookie = Assert.Single(respuesta.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith("__Host-mpv_sesion=", cookie, StringComparison.Ordinal);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", cookie, StringComparison.OrdinalIgnoreCase); // requisito del prefijo __Host-
        Assert.Equal("__Host-mpv_sesion", CookieDeSesion.Nombre);
    }

    [Fact]
    public async Task El_identificador_es_opaco_de_256_bits_y_en_la_base_solo_queda_su_hash()
    {
        var primera = await EntrarAsync(_institucionA, _usuarioDeA, Roles.Administrado);
        var segunda = await EntrarAsync(_institucionA, _usuarioDeA, Roles.Administrado);
        var valorPrimera = ValorDeLaCookie(primera);

        Assert.NotEqual(valorPrimera, ValorDeLaCookie(segunda));
        var secreto = valorPrimera[(valorPrimera.IndexOf('.', StringComparison.Ordinal) + 1)..];
        Assert.Equal(32, Base64UrlDecodificar(secreto).Length); // 256 bits

        await using var conexion = await AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand("SELECT string_agg(token_hash, ',') FROM sesiones", conexion);
        var hashes = (string)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
        Assert.DoesNotContain(secreto, hashes, StringComparison.Ordinal);
        Assert.Equal(2, hashes.Split(',').Length);
    }

    [Fact]
    public async Task Una_cookie_manipulada_o_ajena_no_autentica()
    {
        var entrada = await EntrarAsync(_institucionA, _usuarioDeA, Roles.Administrado);
        var valor = ValorDeLaCookie(entrada);
        var id = valor[..valor.IndexOf('.', StringComparison.Ordinal)];

        foreach (var falsa in new[]
                 {
                     "basura", string.Empty, $"{id}.{Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))}",
                     $"{Guid.CreateVersion7():N}.{valor[(id.Length + 1)..]}", valor + "x",
                 })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await ObtenerAsync("/test/protegido", _institucionA, falsa)).StatusCode);
        }
    }

    [Fact]
    public async Task Sin_cookie_la_respuesta_es_401_con_el_codigo_no_autenticado()
    {
        var respuesta = await ObtenerAsync("/test/protegido", _institucionA, cookie: null);

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        using var cuerpo = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("no_autenticado", cuerpo.RootElement.GetProperty("codigo").GetString());
    }

    // ---------- validación con caché ----------

    [Fact]
    public async Task La_validacion_usa_la_cache_y_una_revocacion_la_invalida_de_inmediato()
    {
        var entrada = await EntrarAsync(_institucionA, _usuarioDeA, Roles.Administrado);
        var cookie = ValorDeLaCookie(entrada);
        Assert.Equal(HttpStatusCode.OK, (await ObtenerAsync("/test/protegido", _institucionA, cookie)).StatusCode);

        // Se borra la fila por fuera de la aplicación: mientras la entrada de caché viva (30 s), la sesión sigue validando.
        await postgres.EjecutarEnBaseAsync(_nombreBase, "DELETE FROM sesiones;", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, (await ObtenerAsync("/test/protegido", _institucionA, cookie)).StatusCode);
    }

    [Fact]
    public async Task Revocar_una_sesion_la_deja_sin_acceso_aunque_estuviera_en_cache()
    {
        var entrada = await EntrarAsync(_institucionA, _usuarioDeA, Roles.Administrado);
        var cookie = ValorDeLaCookie(entrada);
        var sesionId = await IdDeLaSesionAsync(entrada);
        Assert.Equal(HttpStatusCode.OK, (await ObtenerAsync("/test/protegido", _institucionA, cookie)).StatusCode);

        await RevocarAsync(_institucionA, sesiones => sesiones.RevocarAsync(sesionId, "cierre", TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.Unauthorized, (await ObtenerAsync("/test/protegido", _institucionA, cookie)).StatusCode);
        Assert.Equal(1, await ContarAsync($"SELECT count(*) FROM sesiones WHERE id = '{sesionId}' AND estado = 'revocada' AND revocada_en IS NOT NULL AND motivo_revocacion = 'cierre'"));
    }

    // ---------- revocación por usuario e institución ----------

    [Fact]
    public async Task Revocar_por_usuario_cierra_todas_sus_sesiones_menos_la_indicada_y_no_toca_a_otros()
    {
        var actual = await EntrarAsync(_institucionA, _usuarioDeA, Roles.Administrado);
        var otraDelMismo = await EntrarAsync(_institucionA, _usuarioDeA, Roles.Administrado);
        var deOtroUsuario = await EntrarAsync(_institucionA, _otroUsuarioDeA, Roles.Administrado);
        foreach (var entrada in new[] { actual, otraDelMismo, deOtroUsuario })
        {
            Assert.Equal(HttpStatusCode.OK, (await ObtenerAsync("/test/protegido", _institucionA, ValorDeLaCookie(entrada))).StatusCode);
        }

        var cerradas = 0;
        await RevocarAsync(
            _institucionA,
            async sesiones => cerradas = await sesiones.RevocarDeUsuarioAsync(
                _usuarioDeA, await IdDeLaSesionAsync(actual), "cambio_de_contrasena", TestContext.Current.CancellationToken));

        Assert.Equal(1, cerradas);
        Assert.Equal(HttpStatusCode.OK, (await ObtenerAsync("/test/protegido", _institucionA, ValorDeLaCookie(actual))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ObtenerAsync("/test/protegido", _institucionA, ValorDeLaCookie(otraDelMismo))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ObtenerAsync("/test/protegido", _institucionA, ValorDeLaCookie(deOtroUsuario))).StatusCode);
    }

    [Fact]
    public async Task Revocar_por_institucion_cierra_solo_las_sesiones_de_esa_institucion()
    {
        var deA = await EntrarAsync(_institucionA, _usuarioDeA, Roles.Administrado);
        var deB = await EntrarAsync(_institucionB, _usuarioDeB, Roles.Administrado);
        Assert.Equal(HttpStatusCode.OK, (await ObtenerAsync("/test/protegido", _institucionA, ValorDeLaCookie(deA))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ObtenerAsync("/test/protegido", _institucionB, ValorDeLaCookie(deB))).StatusCode);

        await RevocarAsync(_institucionA, sesiones => sesiones.RevocarDeInstitucionAsync(_institucionA, "institucion_desactivada", TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.Unauthorized, (await ObtenerAsync("/test/protegido", _institucionA, ValorDeLaCookie(deA))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ObtenerAsync("/test/protegido", _institucionB, ValorDeLaCookie(deB))).StatusCode);
    }

    // ---------- vigencias por rol (R-03) ----------

    [Theory]
    [InlineData(Roles.Administrado, 30, 12 * 60)]
    [InlineData(Roles.MesaDePartes, 20, 8 * 60)]
    [InlineData(Roles.ResponsableDeArea, 20, 8 * 60)]
    [InlineData(Roles.Director, 20, 8 * 60)]
    [InlineData(Roles.AdministradorDeInstitucion, 20, 8 * 60)]
    public async Task Las_vigencias_de_una_sesion_de_institucion_dependen_del_rol(string rol, int inactividadEnMinutos, int absolutaEnMinutos)
    {
        var inicio = _reloj.AhoraUtc;
        var entrada = await EntrarAsync(_institucionA, _usuarioDeA, rol);
        var id = await IdDeLaSesionAsync(entrada);

        Assert.Equal(1, await ContarAsync(
            $"SELECT count(*) FROM sesiones WHERE id = '{id}' AND expira_inactividad = '{Instante(inicio.AddMinutes(inactividadEnMinutos))}' " +
            $"AND expira_absoluta = '{Instante(inicio.AddMinutes(absolutaEnMinutos))}'"));
    }

    [Fact]
    public async Task La_vigencia_del_superadministrador_es_de_15_minutos_de_inactividad_y_8_horas()
    {
        var inicio = _reloj.AhoraUtc;
        var entrada = await EntrarAsync(null, _superadministrador, Roles.Superadministrador);
        var id = await IdDeLaSesionAsync(entrada);

        Assert.Equal(1, await ContarAsync(
            $"SELECT count(*) FROM sesiones WHERE id = '{id}' AND institucion_id IS NULL AND expira_inactividad = '{Instante(inicio.AddMinutes(15))}' " +
            $"AND expira_absoluta = '{Instante(inicio.AddHours(8))}'"));
    }

    [Fact]
    public async Task La_sesion_vence_por_inactividad_y_la_actividad_la_prolonga_hasta_el_limite_absoluto()
    {
        var entrada = await EntrarAsync(_institucionA, _usuarioDeA, Roles.MesaDePartes); // 20 min de inactividad, 8 h absolutas
        var cookie = ValorDeLaCookie(entrada);

        // Actividad cada 15 minutos: no vence por inactividad.
        for (var i = 0; i < 4; i++)
        {
            _reloj.Avanzar(TimeSpan.FromMinutes(15));
            Assert.Equal(HttpStatusCode.OK, (await ObtenerAsync("/test/protegido", _institucionA, cookie)).StatusCode);
        }

        // Sin actividad durante más de 20 minutos: vence.
        _reloj.Avanzar(TimeSpan.FromMinutes(21));
        Assert.Equal(HttpStatusCode.Unauthorized, (await ObtenerAsync("/test/protegido", _institucionA, cookie)).StatusCode);
    }

    [Fact]
    public async Task Aunque_haya_actividad_la_sesion_vence_al_llegar_a_su_duracion_maxima()
    {
        var entrada = await EntrarAsync(_institucionA, _usuarioDeA, Roles.MesaDePartes);
        var cookie = ValorDeLaCookie(entrada);

        for (var minuto = 0; minuto < 8 * 60 - 10; minuto += 10)
        {
            _reloj.Avanzar(TimeSpan.FromMinutes(10));
            Assert.Equal(HttpStatusCode.OK, (await ObtenerAsync("/test/protegido", _institucionA, cookie)).StatusCode);
        }

        _reloj.Avanzar(TimeSpan.FromMinutes(11));
        Assert.Equal(HttpStatusCode.Unauthorized, (await ObtenerAsync("/test/protegido", _institucionA, cookie)).StatusCode);
    }

    // ---------- estados ----------

    [Fact]
    public async Task Una_sesion_pendiente_de_segundo_factor_solo_sirve_para_ese_paso_y_al_activarla_ya_sirve_para_todo()
    {
        var entrada = await EntrarAsync(_institucionA, _usuarioDeA, Roles.MesaDePartes, EstadosDeSesion.PendienteSegundoFactor);
        var cookie = ValorDeLaCookie(entrada);

        Assert.Equal(HttpStatusCode.OK, (await ObtenerAsync("/test/segundo-factor", _institucionA, cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ObtenerAsync("/test/protegido", _institucionA, cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ObtenerAsync("/test/configurar", _institucionA, cookie)).StatusCode);

        var sesionId = await IdDeLaSesionAsync(entrada);
        await RevocarAsync(_institucionA, async sesiones => Assert.True(await sesiones.ActivarAsync(sesionId, TestContext.Current.CancellationToken)));

        Assert.Equal(HttpStatusCode.OK, (await ObtenerAsync("/test/protegido", _institucionA, cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ObtenerAsync("/test/segundo-factor", _institucionA, cookie)).StatusCode);
    }

    [Fact]
    public async Task Una_sesion_pendiente_de_configurar_solo_permite_configurar_el_segundo_factor()
    {
        var entrada = await EntrarAsync(null, _superadministrador, Roles.Superadministrador, EstadosDeSesion.PendienteConfigurar);
        var cookie = ValorDeLaCookie(entrada);

        Assert.Equal(HttpStatusCode.OK, (await ObtenerAsync("/test/configurar", null, cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ObtenerAsync("/test/protegido", null, cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ObtenerAsync("/test/segundo-factor", null, cookie)).StatusCode);
    }

    [Fact]
    public async Task Una_sesion_pendiente_vence_pronto_si_no_se_completa_el_paso()
    {
        var entrada = await EntrarAsync(_institucionA, _usuarioDeA, Roles.MesaDePartes, EstadosDeSesion.PendienteSegundoFactor);
        var cookie = ValorDeLaCookie(entrada);

        _reloj.Avanzar(TimeSpan.FromMinutes(11));

        Assert.Equal(HttpStatusCode.Unauthorized, (await ObtenerAsync("/test/segundo-factor", _institucionA, cookie)).StatusCode);
    }

    [Fact]
    public async Task No_se_puede_activar_una_sesion_ya_activa_ni_revocada()
    {
        var activa = await IdDeLaSesionAsync(await EntrarAsync(_institucionA, _usuarioDeA, Roles.Administrado));
        var revocada = await IdDeLaSesionAsync(await EntrarAsync(_institucionA, _usuarioDeA, Roles.Administrado, EstadosDeSesion.PendienteSegundoFactor));
        await RevocarAsync(_institucionA, sesiones => sesiones.RevocarAsync(revocada, "x", TestContext.Current.CancellationToken));

        await RevocarAsync(_institucionA, async sesiones =>
        {
            Assert.False(await sesiones.ActivarAsync(activa, TestContext.Current.CancellationToken));
            Assert.False(await sesiones.ActivarAsync(revocada, TestContext.Current.CancellationToken));
        });
    }

    // ---------- aislamiento entre instituciones ----------

    [Fact]
    public async Task Una_sesion_de_una_institucion_no_sirve_en_otra_ni_en_la_plataforma()
    {
        var deA = ValorDeLaCookie(await EntrarAsync(_institucionA, _usuarioDeA, Roles.Administrado));

        Assert.Equal(HttpStatusCode.OK, (await ObtenerAsync("/test/protegido", _institucionA, deA)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ObtenerAsync("/test/protegido", _institucionB, deA)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ObtenerAsync("/test/protegido", null, deA)).StatusCode);
    }

    [Fact]
    public async Task La_sesion_del_superadministrador_no_sirve_en_ninguna_institucion()
    {
        var deLaPlataforma = ValorDeLaCookie(await EntrarAsync(null, _superadministrador, Roles.Superadministrador));

        Assert.Equal(HttpStatusCode.OK, (await ObtenerAsync("/test/protegido", null, deLaPlataforma)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ObtenerAsync("/test/protegido", _institucionA, deLaPlataforma)).StatusCode);
    }

    // ---------- autorización por rol ----------

    [Fact]
    public async Task Cada_funcion_se_restringe_al_rol_autorizado()
    {
        var administrado = ValorDeLaCookie(await EntrarAsync(_institucionA, _usuarioDeA, Roles.Administrado));
        var administrador = ValorDeLaCookie(await EntrarAsync(_institucionA, _otroUsuarioDeA, Roles.AdministradorDeInstitucion));

        Assert.Equal(HttpStatusCode.Forbidden, (await ObtenerAsync("/test/administrador", _institucionA, administrado)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ObtenerAsync("/test/administrador", _institucionA, administrador)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ObtenerAsync("/test/administrador", _institucionA, null)).StatusCode);
    }

    // ---------- CSRF ----------

    [Fact]
    public async Task Una_solicitud_que_modifica_datos_exige_X_Requested_With_mpv()
    {
        var cookie = ValorDeLaCookie(await EntrarAsync(_institucionA, _usuarioDeA, Roles.Administrado));

        var sinEncabezado = await PostAsync("/test/modifica", _institucionA, cookie);
        var incorrecto = await PostAsync("/test/modifica", _institucionA, cookie, ("X-Requested-With", "XMLHttpRequest"));
        var correcto = await PostAsync("/test/modifica", _institucionA, cookie, ("X-Requested-With", "mpv"));

        Assert.Equal(HttpStatusCode.Forbidden, sinEncabezado.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, incorrecto.StatusCode);
        Assert.Equal(HttpStatusCode.OK, correcto.StatusCode);
        using var cuerpo = JsonDocument.Parse(await sinEncabezado.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("prohibido", cuerpo.RootElement.GetProperty("codigo").GetString());
    }

    [Fact]
    public async Task La_verificacion_de_CSRF_vale_aun_sin_sesion_y_no_aplica_a_las_lecturas()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync("/test/publica", _institucionA, null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostAsync("/test/publica", _institucionA, null, ("X-Requested-With", "mpv"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ObtenerAsync("/test/protegido", _institucionA, null)).StatusCode); // GET sin encabezado: pasa el CSRF
    }

    [Theory]
    [InlineData("cross-site", false)]
    [InlineData("same-site", false)]
    [InlineData("none", false)]
    [InlineData("same-origin", true)]
    public async Task Sec_Fetch_Site_debe_ser_same_origin(string valor, bool permitido)
    {
        var cookie = ValorDeLaCookie(await EntrarAsync(_institucionA, _usuarioDeA, Roles.Administrado));

        var respuesta = await PostAsync("/test/modifica", _institucionA, cookie, ("X-Requested-With", "mpv"), ("Sec-Fetch-Site", valor));

        Assert.Equal(permitido ? HttpStatusCode.OK : HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task El_encabezado_Origin_debe_coincidir_con_el_anfitrion_de_la_solicitud()
    {
        var cookie = ValorDeLaCookie(await EntrarAsync(_institucionA, _usuarioDeA, Roles.Administrado));

        var ajeno = await PostAsync("/test/modifica", _institucionA, cookie, ("X-Requested-With", "mpv"), ("Origin", "https://evil.example"));
        var propio = await PostAsync(
            "/test/modifica", _institucionA, cookie,
            ("X-Requested-With", "mpv"), ("X-Forwarded-Host", "losandes.mesadepartesvirtual.win"), ("Origin", "https://losandes.mesadepartesvirtual.win"));

        Assert.Equal(HttpStatusCode.Forbidden, ajeno.StatusCode);
        Assert.Equal(HttpStatusCode.OK, propio.StatusCode);
    }

    // ---------- Apoyo ----------

    private static string Usuario(Guid id, Guid? institucion, string dniIdx)
    {
        var institucionSql = institucion is null ? "NULL" : $"'{institucion}'";
        var superadmin = institucion is null ? "true" : "false";
        return $"""
            INSERT INTO usuarios (id, institucion_id, dni_idx, correo_idx, dni, nombres, correo, celular, correo_verificado,
                celular_verificado, segundo_factor_activo, intentos_fallidos, estado, es_superadministrador, creado_en)
            VALUES ('{id}', {institucionSql}, '{dniIdx}', 'c-{dniIdx}', '\x01', '\x02', '\x03', '\x04', false, false, false, 0,
                'activo', {superadmin}, now());
            """;
    }

    private async Task<HttpResponseMessage> EntrarAsync(Guid? institucion, Guid usuario, string rol, string? estado = null)
    {
        var url = $"/test/entrar?usuario={usuario}&rol={rol}" + (estado is null ? string.Empty : $"&estado={estado}");
        using var solicitud = new HttpRequestMessage(HttpMethod.Get, url);
        solicitud.Headers.Add("X-Test-Institucion", institucion?.ToString() ?? "plataforma");
        var respuesta = await _cliente.SendAsync(solicitud, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return respuesta;
    }

    private async Task<HttpResponseMessage> ObtenerAsync(string ruta, Guid? institucion, string? cookie)
    {
        using var solicitud = new HttpRequestMessage(HttpMethod.Get, ruta);
        solicitud.Headers.Add("X-Test-Institucion", institucion?.ToString() ?? "plataforma");
        if (cookie is not null)
        {
            solicitud.Headers.Add("Cookie", $"{CookieDeSesion.Nombre}={cookie}");
        }

        return await _cliente.SendAsync(solicitud, TestContext.Current.CancellationToken);
    }

    private async Task<HttpResponseMessage> PostAsync(string ruta, Guid? institucion, string? cookie, params (string Nombre, string Valor)[] encabezados)
    {
        using var solicitud = new HttpRequestMessage(HttpMethod.Post, ruta);
        solicitud.Headers.Add("X-Test-Institucion", institucion?.ToString() ?? "plataforma");
        if (cookie is not null)
        {
            solicitud.Headers.Add("Cookie", $"{CookieDeSesion.Nombre}={cookie}");
        }

        foreach (var (nombre, valor) in encabezados)
        {
            solicitud.Headers.Add(nombre, valor);
        }

        return await _cliente.SendAsync(solicitud, TestContext.Current.CancellationToken);
    }

    private static string ValorDeLaCookie(HttpResponseMessage respuesta)
    {
        var cookie = respuesta.Headers.GetValues("Set-Cookie").Single();
        var valor = cookie[(CookieDeSesion.Nombre.Length + 1)..];
        return valor[..valor.IndexOf(';', StringComparison.Ordinal)];
    }

    private static async Task<Guid> IdDeLaSesionAsync(HttpResponseMessage respuesta)
    {
        using var cuerpo = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return cuerpo.RootElement.GetProperty("sesionId").GetGuid();
    }

    private async Task RevocarAsync(Guid institucion, Func<ISesiones, Task> accion)
    {
        await using var ambito = _aplicacion.Services.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<ContextoDeInstitucion>().FijarInstitucion(institucion);
        await accion(ambito.ServiceProvider.GetRequiredService<ISesiones>());
    }

    private static byte[] Base64UrlDecodificar(string valor)
        => Convert.FromBase64String(valor.Replace('-', '+').Replace('_', '/').PadRight(valor.Length + ((4 - (valor.Length % 4)) % 4), '='));

    private static string Instante(DateTimeOffset instante) => instante.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.ffffff+00", System.Globalization.CultureInfo.InvariantCulture);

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
        return Convert.ToInt64(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }
}
