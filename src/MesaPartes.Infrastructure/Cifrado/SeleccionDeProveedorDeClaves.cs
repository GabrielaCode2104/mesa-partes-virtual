using Azure.Core;
using MesaPartes.Application.Puertos;
using Microsoft.Extensions.Configuration;

namespace MesaPartes.Infrastructure.Cifrado;

/// <summary>
/// Elige la envoltura de la clave maestra según la configuración y el entorno (T047, R-05, principio III). <b>Falla
/// cerrada</b>: fuera de desarrollo solo vale <c>KeyVault</c>, y si falta su configuración la aplicación no arranca; nunca
/// recurre a la clave maestra local ni a la bóveda falsa. Los mensajes de error nombran la configuración que falta, pero
/// nunca su valor.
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
/// <item>La credencial de <c>KeyVault</c> la elige <see cref="CredencialDeAzure"/>: identidad administrada fuera de
/// desarrollo y <c>DefaultAzureCredential</c> solo en desarrollo.</item>
/// </list>
/// </remarks>
public static class SeleccionDeProveedorDeClaves
{
    public const string Local = "Local";
    public const string KeyVaultFalso = "KeyVaultFalso";
    public const string KeyVault = "KeyVault";

    public const string ConfiguracionDelProveedor = "Cifrado:Proveedor";
    public const string ConfiguracionDeLaUriDeLaClave = "Cifrado:KeyVault:UriDeLaClave";
    public const string ConfiguracionDeLaSemilla = "Cifrado:SemillaDePlataformaEnvuelta";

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

        if (!EsUno(proveedor, Local, KeyVaultFalso, KeyVault))
        {
            throw new InvalidOperationException(
                $"La configuración {ConfiguracionDelProveedor} no es válida; los valores permitidos son {Local}, {KeyVaultFalso} y {KeyVault}.");
        }

        // Falla cerrada: fuera de desarrollo no hay alternativa a Key Vault, ni siquiera si la clave local está presente.
        if (!esDesarrollo && !Es(proveedor, KeyVault))
        {
            throw new InvalidOperationException(
                $"Fuera del entorno de desarrollo el proveedor de claves debe ser {KeyVault} ({ConfiguracionDelProveedor}); " +
                "la clave maestra local y la bóveda falsa no se usan nunca. La aplicación no puede arrancar.");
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

    private static bool Es(string valor, string esperado) => string.Equals(valor, esperado, StringComparison.OrdinalIgnoreCase);

    private static bool EsUno(string valor, params string[] permitidos) => permitidos.Any(permitido => Es(valor, permitido));
}
