namespace MesaPartes.Application.Puertos;

/// <summary>
/// Bóveda de claves donde vive la clave maestra (KEK) de R-05: Azure Key Vault en producción (T047). Solo envuelve y
/// desenvuelve claves; la KEK nunca sale de la bóveda. Con este puerto se desenvuelve la <b>semilla de plataforma</b>
/// (P023) al arrancar y se envuelven las claves de las instituciones. Un adaptador falso lo implementa en desarrollo y
/// en las pruebas, sin acceso a la nube.
/// </summary>
public interface IBovedaDeClaves
{
    /// <summary>Envuelve una clave con la KEK de la bóveda.</summary>
    byte[] Envolver(byte[] clave);

    /// <summary>
    /// Desenvuelve una clave. Lanza <see cref="System.Security.Cryptography.CryptographicException"/> si la clave envuelta
    /// está alterada o no se envolvió con esta KEK.
    /// </summary>
    byte[] Desenvolver(byte[] envuelta);
}
