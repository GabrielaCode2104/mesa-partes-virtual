using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Invitaciones;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Identidad;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Api.IntegrationTests.Autenticacion;

/// <summary>Cuenta creada por una prueba de acceso (T109, T110): sus datos y, si tiene segundo factor, la clave y los códigos.</summary>
internal sealed record CuentaDePrueba(Guid Id, string Dni, string Correo, string Clave, IReadOnlyList<string> Codigos, Guid? Institucion);

/// <summary>Apoyo de las pruebas de acceso de la historia 4: cuentas, inicio de sesión por HTTP, códigos TOTP y lectura de mensajes y auditoría.</summary>
internal static class ApoyoDeAcceso
{
    public const string SubdominioA = "invita-a";
    public const string SubdominioB = "invita-b";
    public const string Plataforma = "admin";

    /// <summary>
    /// Crea una cuenta en la institución A (o en la plataforma si <paramref name="superadministrador"/>). Con
    /// <paramref name="rolDePersonal"/> deja la invitación usada que le da ese rol; con <paramref name="conSegundoFactor"/> activa el
    /// segundo factor con 10 códigos de recuperación.
    /// </summary>
    public static async Task<CuentaDePrueba> CrearCuentaAsync(
        this EscenarioDeInvitaciones escenario, string dni, string correo, bool conSegundoFactor = false, string? rolDePersonal = null,
        bool superadministrador = false, Guid? institucion = null, string contrasena = EscenarioDeInvitaciones.Contrasena)
    {
        Guid? ambitoDeInstitucion = superadministrador ? null : institucion ?? escenario.InstitucionA;
        await using var ambito = escenario.Ambito(ambitoDeInstitucion);
        var indices = ambito.ServiceProvider.GetRequiredService<CalculadorDeIndiceCiego>();
        var usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var usuario = new Usuario
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = ambitoDeInstitucion,
            UserName = indices.DeDni(dni),
            CorreoIdx = indices.DeCorreo(correo),
            Dni = dni,
            Correo = correo,
            Celular = "987654321",
            Nombres = "Rosa Quispe",
            EsSuperadministrador = superadministrador,
            CorreoVerificado = true,
            CelularVerificado = true,
            CreadoEn = escenario.Reloj.AhoraUtc,
        };
        var creado = await usuarios.CreateAsync(usuario, contrasena);
        Assert.True(creado.Succeeded, string.Join(", ", creado.Errors.Select(e => e.Code)));

        if (rolDePersonal is not null)
        {
            // Un responsable de área exige un área real (el perfil tiene clave foránea hacia areas).
            Guid? areaId = null;
            if (rolDePersonal == Roles.ResponsableDeArea)
            {
                areaId = Guid.CreateVersion7();
                db.Add(new Area { Id = areaId.Value, InstitucionId = ambitoDeInstitucion!.Value, Nombre = $"Área de {dni}", Activa = true });
            }

            // La cuenta de personal activa tiene su perfil (T123): es la fuente del rol y de la baja.
            var perfil = PerfilPersonal.Invitar(ambitoDeInstitucion!.Value, usuario.Id, rolDePersonal, areaId);
            perfil.Activar();
            db.Add(perfil);
            db.Add(new Invitacion
            {
                Id = Guid.CreateVersion7(),
                InstitucionId = ambitoDeInstitucion!.Value,
                UsuarioId = usuario.Id,
                NombresEnClaro = "Rosa Quispe",
                CorreoEnClaro = correo,
                CorreoIdx = indices.DeCorreo(correo),
                Rol = rolDePersonal,
                AreaId = areaId,
                TokenHash = Guid.NewGuid().ToString("N"),
                ExpiraEn = escenario.Reloj.AhoraUtc.AddDays(3),
                UsadaEn = escenario.Reloj.AhoraUtc,
                CreadaPor = escenario.CreadorDeInvitaciones,
            });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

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
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        return new CuentaDePrueba(usuario.Id, dni, correo, clave, codigos, ambitoDeInstitucion);
    }

    public static string SubdominioDe(this CuentaDePrueba cuenta, EscenarioDeInvitaciones escenario)
        => cuenta.Institucion is null ? Plataforma : cuenta.Institucion == escenario.InstitucionB ? SubdominioB : SubdominioA;

    /// <summary>Código de la aplicación autenticadora para el instante actual del reloj simulado.</summary>
    public static string CodigoActual(this EscenarioDeInvitaciones escenario, CuentaDePrueba cuenta)
        => Totp.Calcular(Base32.Decodificar(cuenta.Clave), Totp.PasoDe(escenario.Reloj.AhoraUtc));

    /// <summary><c>POST /auth/iniciar-sesion</c>; la respuesta trae la cookie si las credenciales son correctas.</summary>
    public static Task<HttpResponseMessage> IniciarSesionAsync(
        this EscenarioDeInvitaciones escenario, string subdominio, string dni, string contrasena = EscenarioDeInvitaciones.Contrasena)
        => escenario.PedirAsync(HttpMethod.Post, "/auth/iniciar-sesion", subdominio, new { dni, contrasena });

    /// <summary>
    /// Inicia sesión y devuelve la cookie de una sesión activa. Si la cuenta tiene segundo factor avanza el reloj 31 segundos antes
    /// del código para que cada código sea de un paso de tiempo nuevo (el mismo paso no se acepta dos veces).
    /// </summary>
    public static async Task<string> SesionActivaAsync(
        this EscenarioDeInvitaciones escenario, CuentaDePrueba cuenta, string contrasena = EscenarioDeInvitaciones.Contrasena)
    {
        var subdominio = cuenta.SubdominioDe(escenario);
        var inicio = await escenario.IniciarSesionAsync(subdominio, cuenta.Dni, contrasena);
        Assert.Equal(HttpStatusCode.OK, inicio.StatusCode);
        var cookie = EscenarioDeInvitaciones.CookieDe(inicio);
        if (cuenta.Clave.Length == 0)
        {
            return cookie;
        }

        escenario.Reloj.Avanzar(TimeSpan.FromSeconds(31));
        var verificacion = await escenario.PedirAsync(HttpMethod.Post, "/auth/segundo-factor", subdominio, new { codigo = escenario.CodigoActual(cuenta) }, cookie);
        Assert.Equal(HttpStatusCode.OK, verificacion.StatusCode);
        return cookie;
    }

    /// <summary>Estado HTTP de <c>GET /auth/sesion</c> con la cookie: 200 si la sesión sigue abierta, 401 si se cerró.</summary>
    public static async Task<HttpStatusCode> EstadoDeLaSesionAsync(this EscenarioDeInvitaciones escenario, string subdominio, string cookie)
        => (await escenario.PedirAsync(HttpMethod.Get, "/auth/sesion", subdominio, null, cookie)).StatusCode;

    public static async Task<string> CodigoDelProblemaAsync(this HttpResponseMessage respuesta)
        => (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString()!;

    public static async Task<string> TituloDelProblemaAsync(this HttpResponseMessage respuesta)
        => (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("title").GetString()!;

    /// <summary>Textos de los correos enviados a una dirección (después de ejecutar los envíos pendientes).</summary>
    public static async Task<IReadOnlyList<string>> CorreosAAsync(this EscenarioDeInvitaciones escenario, string correo)
    {
        await escenario.EnviarMensajesPendientesAsync();
        return [.. escenario.Buzon.Mensajes.Where(m => m.Canal == CanalDeMensaje.Correo && m.Destinatario == correo).Select(m => m.Texto)];
    }

    /// <summary>Token del último enlace de restablecimiento enviado a la dirección.</summary>
    public static async Task<string> TokenDeRestablecimientoAsync(this EscenarioDeInvitaciones escenario, string correo)
    {
        var texto = (await escenario.CorreosAAsync(correo)).Last(t => t.Contains("/restablecer-contrasena#token=", StringComparison.Ordinal));
        return Regex.Match(texto, @"/restablecer-contrasena#token=([A-Za-z0-9_\-]+)").Groups[1].Value;
    }

    public static Task<long> EventosDeAuditoriaAsync(this EscenarioDeInvitaciones escenario, string accion)
        => escenario.ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = '{accion}'");

    public static JsonElement Propiedad(this JsonElement elemento, string nombre) => elemento.GetProperty(nombre);
}
