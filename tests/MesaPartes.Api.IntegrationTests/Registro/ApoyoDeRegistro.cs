using System.Net;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Application.Mensajeria;

namespace MesaPartes.Api.IntegrationTests.Registro;

/// <summary>Apoyo de las pruebas del registro de un administrado (T091, T092): llamadas a los endpoints y lectura de lo que dejaron.</summary>
internal static class ApoyoDeRegistro
{
    public const string Subdominio = "invita-a";
    public const string OtroSubdominio = "invita-b";

    public sealed record Datos(
        string Dni = "45879123", string Nombres = "María Elena Quispe Huamán", string Correo = "maria.quispe@gmail.com",
        string Celular = "987654321", string? Contrasena = null);

    /// <summary>Los tres textos legales vigentes tal como los entrega <c>GET /textos-legales</c>.</summary>
    public static async Task<(Guid Terminos, Guid DatosPersonales, Guid Declaracion)> TextosAsync(this EscenarioDeInvitaciones escenario, string subdominio = Subdominio)
    {
        var respuesta = await escenario.PedirAsync(HttpMethod.Get, "/textos-legales", subdominio);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var textos = (await EscenarioDeInvitaciones.JsonAsync(respuesta)).EnumerateArray().ToList();
        Guid Id(string tipo) => textos.Single(t => t.GetProperty("tipo").GetString() == tipo).GetProperty("id").GetGuid();
        return (Id("terminos_notificacion"), Id("datos_personales"), Id("declaracion_jurada"));
    }

    /// <summary>Cuerpo de <c>POST /registro</c> con las tres aceptaciones vigentes; cada prueba puede quitar o cambiar una.</summary>
    public static async Task<Dictionary<string, object?>> CuerpoAsync(
        this EscenarioDeInvitaciones escenario, Datos? datos = null, string subdominio = Subdominio, Guid? terminos = null, Guid? datosPersonales = null, Guid? declaracion = null)
    {
        datos ??= new Datos();
        var (t, d, j) = await escenario.TextosAsync(subdominio);
        return new Dictionary<string, object?>
        {
            ["dni"] = datos.Dni,
            ["nombres"] = datos.Nombres,
            ["correo"] = datos.Correo,
            ["celular"] = datos.Celular,
            ["contrasena"] = datos.Contrasena ?? EscenarioDeInvitaciones.Contrasena,
            ["aceptaciones"] = new Dictionary<string, object?>
            {
                ["terminosNotificacionId"] = terminos ?? t,
                ["datosPersonalesId"] = datosPersonales ?? d,
                ["declaracionJuradaId"] = declaracion ?? j,
            },
        };
    }

    public static async Task<HttpResponseMessage> IniciarAsync(this EscenarioDeInvitaciones escenario, Datos? datos = null, string subdominio = Subdominio)
        => await escenario.PedirAsync(HttpMethod.Post, "/registro", subdominio, await escenario.CuerpoAsync(datos, subdominio));

    public static async Task<Guid> RegistroIdAsync(HttpResponseMessage respuesta)
    {
        Assert.Equal(HttpStatusCode.Accepted, respuesta.StatusCode);
        return (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("registroId").GetGuid();
    }

    /// <summary>Lee los dos códigos que el registro envió (correo y SMS), hoy en el buzón de desarrollo.</summary>
    public static async Task<(string Correo, string Celular)> CodigosAsync(this EscenarioDeInvitaciones escenario)
        => (await escenario.UltimoCodigoAsync(CanalDeMensaje.Correo), await escenario.UltimoCodigoAsync(CanalDeMensaje.Sms));

    public static Task<HttpResponseMessage> VerificarAsync(
        this EscenarioDeInvitaciones escenario, Guid registro, string codigoCorreo, string codigoCelular, string subdominio = Subdominio)
        => escenario.PedirAsync(HttpMethod.Post, $"/registro/{registro}/verificar", subdominio, new { codigoCorreo, codigoCelular });

    public static async Task<string> CodigoDelProblemaAsync(HttpResponseMessage respuesta)
        => (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString()!;

    public static JsonElement Propiedad(this JsonElement elemento, string nombre) => elemento.GetProperty(nombre);
}
