using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using Microsoft.AspNetCore.Identity;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Valida y asigna una contraseña nueva con las reglas de Identity (T112, R-06): la política de contraseñas, el hash y el cambio
/// del sello de seguridad, que invalida los enlaces de recuperación pendientes. No cierra sesiones ni audita: eso lo decide el
/// caso de uso.
/// </summary>
public sealed class AplicadorDeContrasena(UserManager<Usuario> usuarios, IReloj reloj)
{
    /// <summary>Error de dominio cuando la contraseña nueva no cumple la política (se reintenta con otra).</summary>
    public static ErrorDeDominio ContrasenaInsegura => ErrorDeDominio.Validacion(
        "contrasena_insegura",
        "La contraseña no es segura. Use al menos 12 caracteres, que no sea una contraseña común y que no contenga su DNI.");

    public async Task<bool> EsValidaAsync(Usuario usuario, string contrasenaNueva)
    {
        foreach (var validador in usuarios.PasswordValidators)
        {
            if (!(await validador.ValidateAsync(usuarios, usuario, contrasenaNueva)).Succeeded)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Guarda el hash de la contraseña nueva y renueva el sello de seguridad; la contraseña debe haberse validado antes.</summary>
    public async Task AplicarAsync(Usuario usuario, string contrasenaNueva)
    {
        usuario.PasswordHash = usuarios.PasswordHasher.HashPassword(usuario, contrasenaNueva);
        usuario.ContrasenaCambiadaEn = reloj.AhoraUtc;
        var resultado = await usuarios.UpdateSecurityStampAsync(usuario);
        if (!resultado.Succeeded)
        {
            throw new InvalidOperationException("No se pudo guardar la contraseña nueva.");
        }
    }
}

/// <summary>
/// Verifica el código de la aplicación autenticadora de una cuenta con el segundo factor activo (T112, T113, FR-023): rechaza un
/// código ya usado o de un paso anterior y guarda el paso aceptado con el control de concurrencia de la fila.
/// </summary>
public sealed class VerificadorDeSegundoFactor(UserManager<Usuario> usuarios, IReloj reloj)
{
    public async Task<bool> VerificarAsync(Usuario usuario, string? codigo)
    {
        if (codigo is null)
        {
            return false;
        }

        var clave = await usuarios.GetAuthenticatorKeyAsync(usuario);
        var paso = clave is null ? null : Totp.Validar(clave, codigo, reloj.AhoraUtc, usuario.UltimoPasoTotp);
        if (paso is null)
        {
            return false;
        }

        usuario.UltimoPasoTotp = paso;
        return (await usuarios.UpdateAsync(usuario)).Succeeded;
    }
}

/// <summary>Publicación de los envíos de la bandeja de salida sin fallar la operación de negocio ya confirmada.</summary>
internal static class BandejaDeSalidaExtensiones
{
    /// <summary>Sin servidor de trabajos el mensaje queda pendiente y el barrido recurrente (P025) lo publica.</summary>
    public static async Task PublicarSinFallarAsync(this IBandejaDeSalida bandeja, CancellationToken cancelacion)
    {
        try
        {
            await bandeja.PublicarPendientesAsync(cancelacion);
        }
        catch (InvalidOperationException)
        {
            // El mensaje ya está guardado en la bandeja; el barrido lo publicará.
        }
    }
}
