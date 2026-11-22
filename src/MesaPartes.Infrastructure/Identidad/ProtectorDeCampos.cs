using System.Text;
using MesaPartes.Application.Puertos;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Cifra y descifra campos con AES-256-GCM usando la clave de datos de la institución del contexto y datos
/// asociados completos <c>institucion|tabla|columna|fila</c> (R-05). Provisional de T026; T042 lo promueve a
/// <c>IProtectorDeDatos</c>. No existe ninguna ruta que devuelva un valor sin cifrar.
/// </summary>
public sealed class ProtectorDeCampos(IProveedorDeClaves claves, IContextoDeInstitucion contexto)
{
    public byte[] Cifrar(string texto, string tabla, string columna, Guid fila)
    {
        var institucionId = contexto.IdDeClaves();
        var version = claves.VersionActiva(institucionId);
        var clave = claves.ObtenerClaveDeDatos(institucionId, version);
        return SobreAesGcm.Cifrar(clave, version, Encoding.UTF8.GetBytes(texto), DatosAsociados(tabla, columna, fila));
    }

    public string Descifrar(byte[] sobre, string tabla, string columna, Guid fila)
    {
        var institucionId = contexto.IdDeClaves();
        var clave = claves.ObtenerClaveDeDatos(institucionId, SobreAesGcm.LeerVersionDeClave(sobre));
        var texto = SobreAesGcm.Descifrar(clave, sobre, DatosAsociados(tabla, columna, fila));
        return Encoding.UTF8.GetString(texto);
    }

    private byte[] DatosAsociados(string tabla, string columna, Guid fila)
        => Encoding.UTF8.GetBytes($"{contexto.Etiqueta()}|{tabla}|{columna}|{fila:N}");
}
