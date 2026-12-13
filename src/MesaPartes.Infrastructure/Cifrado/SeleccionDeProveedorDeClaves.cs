using Azure.Core;
using MesaPartes.Application.Puertos;
using Microsoft.Extensions.Configuration;

namespace MesaPartes.Infrastructure.Cifrado;

/// <summary>
/// Elige la envoltura de la clave maestra según la configuración y el entorno (T047, R-05, principio III). <b>Falla
/// cerrada</b>: fuera de desarrollo vale <c>KeyVault</c>, que es el valor por defecto, o <c>VariableDeEntorno</c> solo si se
/// elige de forma explícita (enmienda 24, T449); si falta su configuración la aplicación no arranca, y nunca recurre a la
/// clave maestra local ni a la bóveda falsa. Los mensajes de error nombran la configuración que falta, pero nunca su valor.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><c>Cifrado:Proveedor</c>: <c>Local</c> (clave maestra de User Secrets; es el valor por defecto en desarrollo),
/// <c>KeyVaultFalso</c> (bóveda falsa con AES-GCM; desarrollo y pruebas) o <c>KeyVault</c> (Azure Key Vault; es el valor por
/// defecto fuera de desarrollo).</item>
/// <item><c>KeyVault</c> exige <c>Cifrado:KeyVault:UriDeLaClave</c> (URI https de la KEK) y
/// <c>Cifrado:SemillaDePlataformaEnvuelta</c> (base64 del secreto <c>plataforma-semilla-envuelta</c>, que en Azure llega por
/// una referencia de secreto de Key Vault).</item>
/// <item><c>Local</c> y <c>KeyVaultFalso</c> usan <c>Cifrado:ClaveMaestraLocal</c> (T044).</item>
/// <item><c>VariableDeEntorno</c> (enmienda 24, R-227: la API en Render sin Key Vault, desviación aprobada del principio III)
/// usa <c>Cifrado:ClaveMaestra</c>, una clave de exactamente 256 bits en base64, distinta de la de desarrollo. Vale en
/// cualquier entorno, pero solo con <c>Cifrado:Proveedor = VariableDeEntorno</c>: tenerla configurada no basta.</item>
/// <item>La credencial de <c>KeyVault</c> la elige <see cref="CredencialDeAzure"/>: identidad administrada fuera de
/// desarrollo y <c>DefaultAzureCredential</c> solo en desarrollo.</item>
/// </list>
/// </remarks>
public static class SeleccionDeProveedorDeClaves
{
    public const string Local = "Local";
    public const string KeyVaultFalso = "KeyVaultFalso";
    public const string KeyVault = "KeyVault";
    public const string VariableDeEntorno = "VariableDeEntorno";

    public const string ConfiguracionDelProveedor = "Cifrado:Proveedor";
    public const string ConfiguracionDeLaUriDeLaClave = "Cifrado:KeyVault:UriDeLaClave";
    public const string ConfiguracionDeLaSemilla = "Cifrado:SemillaDePlataformaEnvuelta";
    public const string ConfiguracionDeLaClaveMaestra = "Cifrado:ClaveMaestra";

    /// <param name="configuracion">Configuración de la aplicación.</param>
    /// <param name="esDesarrollo">Verdadero solo en el entorno <c>Development</c>.</param>
    /// <param name="fabricaDeBoveda">
    /// Cómo crear la bóveda real a partir de la URI de la KEK y de la credencial elegida para el entorno
    /// (<see cref="CredencialDeAzure.Elegir"/>); por defecto, <see cref="BovedaDeClavesKeyVault.Crear"/>. Las pruebas la
    /// reemplazan para no llegar a Azure y comprobar qué credencial se eligió.
    /// </param>
    public static IEnvolturaDeClaveMaestra Crear(
        IConfiguration configuracion, bool esDesarrollo, Func<Uri, TokenCredential, IBovedaDeClaves>? fabricaDeBoveda = null)
    {
        ArgumentNullException.ThrowIfNull(configuracion);

        var proveedor = configuracion[ConfiguracionDelProveedor]?.Trim();
        if (string.IsNullOrEmpty(proveedor))
        {
            proveedor = esDesarrollo ? Local : KeyVault;
        }

        if (!EsUno(proveedor, Local, KeyVaultFalso, KeyVault, VariableDeEntorno))
        {
            throw new InvalidOperationException(
                $"La configuración {ConfiguracionDelProveedor} no es válida; los valores permitidos son {Local}, {KeyVaultFalso}, {KeyVault} y {VariableDeEntorno}.");
        }

        // Falla cerrada: fuera de desarrollo solo Key Vault (por defecto) o la clave del entorno elegida a propósito; nunca la
        // clave local de desarrollo ni la bóveda falsa, aunque estén presentes.
        if (!esDesarrollo && !EsUno(proveedor, KeyVault, VariableDeEntorno))
        {
            throw new InvalidOperationException(
                $"Fuera del entorno de desarrollo el proveedor de claves debe ser {KeyVault} o {VariableDeEntorno} ({ConfiguracionDelProveedor}); " +
                "la clave maestra local y la bóveda falsa no se usan nunca. La aplicación no puede arrancar.");
        }

        if (Es(proveedor, VariableDeEntorno))
        {
            // T449: la misma envoltura AES-256-GCM y la misma derivación HKDF que la clave local, con la clave del despliegue.
            return new EnvolturaLocalDeClaveMaestra(LeerClaveDelEntorno(configuracion));
        }

        if (Es(proveedor, Local))
        {
            return EnvolturaLocalDeClaveMaestra.DesdeBase64(configuracion[EnvolturaLocalDeClaveMaestra.NombreDeLaConfiguracion]);
        }

        if (Es(proveedor, KeyVaultFalso))
        {
            var boveda = new BovedaDeClavesFalsa(LeerClaveLocal(configuracion));
            return new ProveedorDeClavesKeyVault(boveda, SemillaConfigurada(configuracion) ?? boveda.SemillaEnvueltaDeDesarrollo());
        }

        var semilla = SemillaConfigurada(configuracion)
            ?? throw new InvalidOperationException($"Falta la configuración {ConfiguracionDeLaSemilla} (secreto plataforma-semilla-envuelta de Key Vault); la aplicación no puede arrancar sin ella.");
        var uri = LeerUriDeLaClave(configuracion);
        var fabrica = fabricaDeBoveda ?? ((identificador, credencial) => BovedaDeClavesKeyVault.Crear(identificador, credencial));
        return new ProveedorDeClavesKeyVault(fabrica(uri, CredencialDeAzure.Elegir(esDesarrollo)), semilla);
    }

    /// <summary>URI https de la KEK (<see cref="ConfiguracionDeLaUriDeLaClave"/>); lanza si falta o no es válida.</summary>
    internal static Uri LeerUriDeLaClave(IConfiguration configuracion)
    {
        var texto = configuracion[ConfiguracionDeLaUriDeLaClave];
        if (string.IsNullOrWhiteSpace(texto))
        {
            throw new InvalidOperationException(
                $"Falta la configuración {ConfiguracionDeLaUriDeLaClave} (URI de la KEK de Key Vault); la aplicación no puede arrancar sin ella.");
        }

        return Uri.TryCreate(texto.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            ? uri
            : throw new InvalidOperationException($"La configuración {ConfiguracionDeLaUriDeLaClave} debe ser una URI https.");
    }

    private static byte[]? SemillaConfigurada(IConfiguration configuracion)
    {
        var texto = configuracion[ConfiguracionDeLaSemilla];
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var buffer = new byte[texto.Length];
        return Convert.TryFromBase64String(texto.Trim(), buffer, out var escritos)
            ? buffer[..escritos]
            : throw new InvalidOperationException($"La configuración {ConfiguracionDeLaSemilla} debe estar en base64.");
    }

    private static byte[] LeerClaveLocal(IConfiguration configuracion)
    {
        var texto = configuracion[EnvolturaLocalDeClaveMaestra.NombreDeLaConfiguracion];
        if (string.IsNullOrWhiteSpace(texto))
        {
            throw new InvalidOperationException(
                $"Falta la configuración {EnvolturaLocalDeClaveMaestra.NombreDeLaConfiguracion} (ver T044), que la bóveda falsa usa como clave.");
        }

        var buffer = new byte[33];
        return Convert.TryFromBase64String(texto.Trim(), buffer, out var escritos) && escritos == 32
            ? buffer[..32]
            : throw new InvalidOperationException(
                $"La configuración {EnvolturaLocalDeClaveMaestra.NombreDeLaConfiguracion} debe ser una clave de 256 bits en base64.");
    }

    /// <summary>
    /// Clave de <see cref="ConfiguracionDeLaClaveMaestra"/> (T449): exactamente 32 bytes en base64; si no, la aplicación no
    /// arranca. Los mensajes nombran la configuración y nunca incluyen su valor, ni siquiera en parte.
    /// </summary>
    private static byte[] LeerClaveDelEntorno(IConfiguration configuracion)
    {
        var texto = configuracion[ConfiguracionDeLaClaveMaestra];
        if (string.IsNullOrWhiteSpace(texto))
        {
            throw new InvalidOperationException(
                $"Falta la configuración {ConfiguracionDeLaClaveMaestra} (variable de entorno secreta Cifrado__ClaveMaestra); la aplicación no puede arrancar sin ella.");
        }

        // Un byte de más: una clave más larga que 32 bytes no cabe y también se rechaza.
        var buffer = new byte[33];
        try
        {
            if (!Convert.TryFromBase64String(texto.Trim(), buffer, out var escritos) || escritos != 32)
            {
                throw new InvalidOperationException(
                    $"La configuración {ConfiguracionDeLaClaveMaestra} debe ser una clave de exactamente 256 bits (32 bytes) en base64; la aplicación no puede arrancar.");
            }

            return buffer[..32];
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(buffer);
        }
    }

    private static bool Es(string valor, string esperado) => string.Equals(valor, esperado, StringComparison.OrdinalIgnoreCase);

    private static bool EsUno(string valor, params string[] permitidos) => permitidos.Any(permitido => Es(valor, permitido));
}
