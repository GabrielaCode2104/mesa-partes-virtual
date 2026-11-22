namespace MesaPartes.Application.Puertos;

/// <summary>
/// Envuelve y desenvuelve claves con la clave maestra (KEK) de R-05. En desarrollo y pruebas la KEK sale de User
/// Secrets; en producción vive en Azure Key Vault (T047) y nunca sale de él. La clave maestra no se expone nunca.
/// </summary>
public interface IEnvolturaDeClaveMaestra
{
    /// <summary>Envuelve una clave ligándola a los datos asociados (institución y propósito).</summary>
    byte[] Envolver(byte[] clave, byte[] datosAsociados);

    /// <summary>Desenvuelve una clave; lanza <see cref="System.Security.Cryptography.CryptographicException"/> si no coincide.</summary>
    byte[] Desenvolver(byte[] envuelta, byte[] datosAsociados);

    /// <summary>
    /// Clave de plataforma de 256 bits para el propósito indicado (<c>datos</c> o <c>indice</c>). No se guarda en
    /// <c>claves_institucion</c> (que exige una institución): se deriva de la clave maestra.
    /// </summary>
    byte[] ClaveDePlataforma(string proposito);
}
