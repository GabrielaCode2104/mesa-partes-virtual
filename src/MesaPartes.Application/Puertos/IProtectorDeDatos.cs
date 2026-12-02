namespace MesaPartes.Application.Puertos;

/// <summary>
/// Cifra y descifra datos personales con AES-256-GCM (R-05, FR-034). Usa la clave de datos de la institución del
/// <see cref="IContextoDeInstitucion"/> y datos asociados completos <c>institucion|tabla|columna|fila</c>: un valor
/// copiado a otra fila, columna, tabla o institución no se descifra. Falla cerrado: sin institución fijada ni
/// ámbito de plataforma declarado lanza <see cref="InvalidOperationException"/>. No existe ninguna ruta que
/// devuelva un valor sin cifrar.
/// </summary>
public interface IProtectorDeDatos
{
    /// <summary>Cifra con la versión activa de la clave; el sobre lleva esa versión en su encabezado.</summary>
    byte[] Cifrar(string texto, string tabla, string columna, Guid fila);

    /// <summary>
    /// Descifra con la versión de clave indicada en el encabezado del sobre. Lanza
    /// <see cref="System.Security.Cryptography.CryptographicException"/> si el valor fue alterado, tiene un formato
    /// inválido o los datos asociados no coinciden.
    /// </summary>
    string Descifrar(byte[] sobre, string tabla, string columna, Guid fila);

    /// <summary>Cifra contenido binario (un documento adjunto, T250) con el mismo sobre y los mismos datos asociados.</summary>
    byte[] CifrarBytes(ReadOnlySpan<byte> contenido, string tabla, string columna, Guid fila);

    /// <summary>Descifra contenido binario; las mismas excepciones que <see cref="Descifrar"/>.</summary>
    byte[] DescifrarBytes(byte[] sobre, string tabla, string columna, Guid fila);
}
