namespace MesaPartes.Domain.Compartido;

/// <summary>
/// Identificadores UUID versión 7 (RFC 9562): los 48 bits altos son la hora en milisegundos, de modo que ordenan
/// por creación y mantienen compactos los índices de PostgreSQL. La aplicación los genera antes de guardar (R-04,
/// R-05: el cifrado de campos necesita conocer la fila). La hora sale del <see cref="IReloj"/>, no del sistema.
/// </summary>
public static class Identificadores
{
    private const int Version = 7;

    public static Guid Nuevo(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        return Guid.CreateVersion7(reloj.AhoraUtc);
    }

    /// <summary>Indica si el identificador es un UUID versión 7 con la variante del RFC.</summary>
    public static bool EsUuidV7(Guid identificador)
    {
        Span<byte> bytes = stackalloc byte[16];
        identificador.TryWriteBytes(bytes, bigEndian: true, out _);
        return (bytes[6] >> 4) == Version && (bytes[8] & 0xC0) == 0x80;
    }

    /// <summary>Instante (UTC, con precisión de milisegundos) incrustado en un UUID versión 7.</summary>
    public static DateTimeOffset InstanteDe(Guid identificador)
    {
        if (!EsUuidV7(identificador))
        {
            throw new ArgumentException("El identificador no es un UUID versión 7.", nameof(identificador));
        }

        Span<byte> bytes = stackalloc byte[16];
        identificador.TryWriteBytes(bytes, bigEndian: true, out _);
        long milisegundos = 0;
        for (var i = 0; i < 6; i++)
        {
            milisegundos = (milisegundos << 8) | bytes[i];
        }

        return DateTimeOffset.FromUnixTimeMilliseconds(milisegundos);
    }
}
