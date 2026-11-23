namespace MesaPartes.Application.Puertos;

/// <summary>
/// Construye los enlaces que se envían por correo y SMS (T053, RNF-12). El token de un solo uso va siempre en el
/// fragmento de la URL (<c>#token=...</c>), que el navegador no envía al servidor, a Cloudflare ni en el encabezado
/// Referer; nunca en la ruta ni en la consulta.
/// </summary>
public interface IConstructorDeEnlaces
{
    /// <summary>Enlace de activación de una invitación: <c>/invitacion#token=...</c> en el subdominio de la institución.</summary>
    string EnlaceDeInvitacion(string subdominio, string token);

    /// <summary>Enlace para restablecer la contraseña: <c>/restablecer-contrasena#token=...</c>.</summary>
    string EnlaceDeRestablecimiento(string subdominio, string token);
}
