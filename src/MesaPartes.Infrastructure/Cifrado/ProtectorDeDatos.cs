using System.Text;
using MesaPartes.Application.Puertos;

namespace MesaPartes.Infrastructure.Cifrado;

/// <summary>
/// Implementa <see cref="IProtectorDeDatos"/> (T042, R-05): AES-256-GCM con la clave de datos de la institución del
/// contexto y datos asociados completos <c>institucion|tabla|columna|fila</c>. Sin institución fijada ni ámbito de
/// plataforma declarado el contexto lanza excepción: nunca se usa la clave de plataforma por defecto.
/// </summary>
public sealed class ProtectorDeDatos(IProveedorDeClaves claves, IContextoDeInstitucion contexto) : IProtectorDeDatos
{
    public byte[] Cifrar(string texto, string tabla, string columna, Guid fila)
    {
        ArgumentNullException.ThrowIfNull(texto);
        return CifrarBytes(Encoding.UTF8.GetBytes(texto), tabla, columna, fila);
    }

    public string Descifrar(byte[] sobre, string tabla, string columna, Guid fila)
        => Encoding.UTF8.GetString(DescifrarBytes(sobre, tabla, columna, fila));

    public byte[] CifrarBytes(ReadOnlySpan<byte> contenido, string tabla, string columna, Guid fila)
    {
        var institucionId = contexto.IdDeClaves();
        var version = claves.VersionActiva(institucionId);
        var clave = claves.ObtenerClaveDeDatos(institucionId, version);
        return SobreAesGcm.Cifrar(clave, version, contenido, DatosAsociados(tabla, columna, fila));
    }

    public byte[] DescifrarBytes(byte[] sobre, string tabla, string columna, Guid fila)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        var institucionId = contexto.IdDeClaves();
        var clave = claves.ObtenerClaveDeDatos(institucionId, SobreAesGcm.LeerVersionDeClave(sobre));
        return SobreAesGcm.Descifrar(clave, sobre, DatosAsociados(tabla, columna, fila));
    }

    /// <summary>Datos asociados <c>institucion|tabla|columna|id_fila</c> (R-05).</summary>
    private byte[] DatosAsociados(string tabla, string columna, Guid fila)
        => Encoding.UTF8.GetBytes($"{contexto.Etiqueta()}|{tabla}|{columna}|{fila:N}");
}
