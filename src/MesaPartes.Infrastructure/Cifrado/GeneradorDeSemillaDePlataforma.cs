using System.Security.Cryptography;
using Azure;
using Azure.Core;
using Azure.Identity;
using MesaPartes.Application.Puertos;
using Microsoft.Extensions.Configuration;

namespace MesaPartes.Infrastructure.Cifrado;

/// <summary>
/// Modo de línea de comandos de un solo uso (T047, P039, T046 paso 5): genera la semilla de plataforma envuelta con la KEK de
/// Key Vault y la imprime, para que la persona responsable la guarde con
/// <c>az keyvault secret set --name plataforma-semilla-envuelta</c> desde su <c>az login</c>. No levanta la API, no usa la base
/// de datos, no escribe en el vault ni en ningún archivo, y la identidad del backend no necesita permiso para crear secretos.
/// </summary>
/// <remarks>
/// Antes de imprimir comprueba que la semilla se desenvuelve con la misma KEK y tiene 256 bits (lo mismo que hará la
/// aplicación al arrancar), de modo que un permiso o una clave mal configurados se descubren aquí y no en producción. La semilla
/// envuelta va por la salida estándar, sola en una línea; las instrucciones, por la de errores. Si falla, no imprime nada en la
/// salida estándar y devuelve 1.
/// </remarks>
public static class GeneradorDeSemillaDePlataforma
{
    /// <summary>Argumento de línea de comandos que activa el modo.</summary>
    public const string Argumento = "--generar-semilla-de-plataforma";

    /// <summary>Nombre del secreto del vault donde se guarda la semilla envuelta.</summary>
    public const string NombreDelSecreto = "plataforma-semilla-envuelta";

    /// <returns>0 si imprimió la semilla envuelta; 1 si falta la configuración o la bóveda rechazó la operación.</returns>
    public static int Ejecutar(
        IConfiguration configuracion,
        bool esDesarrollo,
        TextWriter salida,
        TextWriter error,
        Func<Uri, TokenCredential, IBovedaDeClaves>? fabricaDeBoveda = null)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        ArgumentNullException.ThrowIfNull(salida);
        ArgumentNullException.ThrowIfNull(error);

        try
        {
            var uri = SeleccionDeProveedorDeClaves.LeerUriDeLaClave(configuracion);
            var fabrica = fabricaDeBoveda ?? ((identificador, credencial) => BovedaDeClavesKeyVault.Crear(identificador, credencial));
            var boveda = fabrica(uri, CredencialDeAzure.Elegir(esDesarrollo));

            var semillaEnvuelta = ProveedorDeClavesKeyVault.GenerarSemillaEnvuelta(boveda);
            _ = new ProveedorDeClavesKeyVault(boveda, semillaEnvuelta); // se desenvuelve y se comprueba que tiene 256 bits

            salida.WriteLine(Convert.ToBase64String(semillaEnvuelta));
            error.WriteLine("Semilla de plataforma envuelta con la KEK y verificada (se desenvuelve y tiene 256 bits).");
            error.WriteLine($"Guárdela UNA sola vez: az keyvault secret set --vault-name <vault> --name {NombreDelSecreto} --value <la línea impresa>");
            error.WriteLine("No repita el comando si el secreto ya existe: otra semilla dejaría ilegibles los datos de plataforma.");
            return 0;
        }
        catch (InvalidOperationException excepcion)
        {
            // Configuración que falta o no es válida: el mensaje nombra la configuración, nunca su valor.
            error.WriteLine(excepcion.Message);
            return 1;
        }
        catch (Exception excepcion) when (excepcion is RequestFailedException or CryptographicException or AuthenticationFailedException)
        {
            error.WriteLine(
                $"No se pudo generar la semilla con la KEK de Key Vault ({excepcion.GetType().Name}). " +
                "Compruebe que hizo az login, que tiene el rol Key Vault Crypto Officer y que la clave permite wrapKey y unwrapKey. " +
                "Ejecútelo en el entorno Development: en Production solo se usa la identidad administrada del backend.");
            return 1;
        }
    }
}
