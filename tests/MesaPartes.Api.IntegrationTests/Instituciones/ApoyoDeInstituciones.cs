using System.Net.Http.Headers;
using System.Text;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Domain.Seguridad;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Api.IntegrationTests.Instituciones;

/// <summary>
/// Apoyo de las pruebas de la historia 1 (T075, T076): sesiones de superadministrador y de personal creadas sin repetir el flujo
/// completo de inicio de sesión (ya cubierto por las pruebas de T062 y T064), peticiones al acceso de plataforma y PNG mínimos.
/// </summary>
internal static class ApoyoDeInstituciones
{
    public const string Plataforma = "admin";

    /// <summary>Superadministrador activo (fila en <c>usuarios</c> sin institución) con una sesión activa; devuelve su cookie.</summary>
    public static async Task<(Guid UsuarioId, string Cookie)> IniciarSesionDeSuperadministradorAsync(this EscenarioDeInvitaciones escenario)
    {
        var id = Guid.CreateVersion7();
        await escenario.EjecutarComoPropietarioAsync($"""
            INSERT INTO usuarios (id, institucion_id, dni_idx, correo_idx, dni, nombres, correo, celular, correo_verificado,
                celular_verificado, segundo_factor_activo, intentos_fallidos, estado, es_superadministrador, creado_en)
            VALUES ('{id}', NULL, 'dni-super-{id:N}', 'c-super-{id:N}', '\x01', '\x02', '\x03', '\x04', true, false, true, 0, 'activo', true, now());
            """);

        await using var ambito = escenario.Ambito(null);
        var sesion = await ambito.ServiceProvider.GetRequiredService<ISesiones>()
            .CrearAsync(id, null, Roles.Superadministrador, EstadosDeSesion.Activa, TestContext.Current.CancellationToken);
        return (id, sesion.Cookie);
    }

    /// <summary>Sesión activa de la cuenta de la institución (la creadora de las invitaciones del escenario) con el rol indicado.</summary>
    public static async Task<string> IniciarSesionDeInstitucionAsync(
        this EscenarioDeInvitaciones escenario, Guid institucion, string rol = Roles.AdministradorDeInstitucion)
    {
        await using var ambito = escenario.Ambito(institucion);
        var sesion = await ambito.ServiceProvider.GetRequiredService<ISesiones>()
            .CrearAsync(escenario.CreadorDeInvitaciones, institucion, rol, EstadosDeSesion.Activa, TestContext.Current.CancellationToken);
        return sesion.Cookie;
    }

    /// <summary>Cuerpo de <c>POST /plataforma/instituciones</c> con valores válidos que cada prueba puede cambiar.</summary>
    public static object NuevaInstitucion(
        string subdominio = "colegio-nuevo",
        string nombre = "Colegio Nuevo",
        string tipo = "privada",
        string color = "#1F3A5F",
        string nombresAdministrador = "Rosa Quispe Mamani",
        string correoAdministrador = "rosa.quispe@ejemplo.pe")
        => new
        {
            nombre,
            tipo,
            subdominio,
            colorInstitucional = color,
            primerAdministrador = new { nombres = nombresAdministrador, correo = correoAdministrador },
        };

    /// <summary>Sube un archivo como <c>multipart/form-data</c> (campo <c>archivo</c>) al acceso de plataforma.</summary>
    public static async Task<HttpResponseMessage> SubirLogotipoAsync(
        this EscenarioDeInvitaciones escenario, Guid institucion, byte[] contenido, string cookie,
        string nombreDeArchivo = "logo.png", string tipoDeContenido = "image/png")
    {
        using var solicitud = new HttpRequestMessage(HttpMethod.Put, $"/plataforma/instituciones/{institucion}/logotipo");
        solicitud.Headers.Add("X-Forwarded-Host", $"{Plataforma}.{EscenarioDeInvitaciones.Dominio}");
        solicitud.Headers.Add("X-Origin-Secret", EscenarioDeInvitaciones.Secreto);
        solicitud.Headers.Add("X-Requested-With", "mpv");
        solicitud.Headers.Add("Cookie", $"__Host-mpv_sesion={cookie}");
        var archivo = new ByteArrayContent(contenido);
        archivo.Headers.ContentType = new MediaTypeHeaderValue(tipoDeContenido);
        solicitud.Content = new MultipartFormDataContent { { archivo, "archivo", nombreDeArchivo } };
        return await escenario.Cliente.SendAsync(solicitud, TestContext.Current.CancellationToken);
    }

    /// <summary>PNG mínimo válido (firma e IHDR) de las dimensiones indicadas, con relleno opcional.</summary>
    public static byte[] Png(int ancho, int alto, int relleno = 0)
    {
        var bytes = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13 };
        bytes.AddRange(Encoding.ASCII.GetBytes("IHDR"));
        bytes.AddRange([(byte)(ancho >> 24), (byte)(ancho >> 16), (byte)(ancho >> 8), (byte)ancho]);
        bytes.AddRange([(byte)(alto >> 24), (byte)(alto >> 16), (byte)(alto >> 8), (byte)alto]);
        bytes.AddRange([8, 6, 0, 0, 0, 0, 0, 0, 0]);
        bytes.AddRange(new byte[relleno]);
        return [.. bytes];
    }
}
