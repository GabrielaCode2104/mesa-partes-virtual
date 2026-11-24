using Azure.Core;
using Azure.Identity;

namespace MesaPartes.Infrastructure.Cifrado;

/// <summary>
/// Credencial con la que se llega a Azure Key Vault según el entorno (T047, principio III). En producción solo vale la
/// <b>identidad administrada</b> del backend: <see cref="DefaultAzureCredential"/> prueba una cadena de orígenes (variables de
/// entorno, <c>az login</c>, Visual Studio…) y en un contenedor podría terminar usando una credencial que nadie previó, así que
/// solo se permite en desarrollo, donde la persona responsable entra con <c>az login</c> o con Visual Studio.
/// </summary>
public static class CredencialDeAzure
{
    public static TokenCredential Elegir(bool esDesarrollo)
        => esDesarrollo
            ? new DefaultAzureCredential()
            : new ManagedIdentityCredential(ManagedIdentityId.SystemAssigned);
}
