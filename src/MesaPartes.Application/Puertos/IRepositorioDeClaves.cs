using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Puertos;

/// <summary>
/// Acceso a la tabla de plataforma <c>claves_institucion</c> (T034, T042). Solo lo usa el servicio de cifrado, con el
/// rol de base de datos <c>mpv_cifrado</c>: ni la API ni los usuarios la consultan. Guarda siempre las claves
/// envueltas con la clave maestra y conserva todas las versiones para descifrar los datos antiguos.
/// </summary>
public interface IRepositorioDeClaves
{
    /// <summary>Versión activa de la institución, o <c>null</c> si todavía no tiene claves.</summary>
    ClaveInstitucion? ObtenerActiva(Guid institucionId);

    /// <summary>Una versión concreta (activa o retirada), o <c>null</c> si no existe.</summary>
    ClaveInstitucion? Obtener(Guid institucionId, int version);

    /// <summary>
    /// Agrega una versión. Devuelve <c>false</c> si otra solicitud ya la creó (clave primaria o versión activa
    /// duplicadas); quien llama debe volver a leer.
    /// </summary>
    bool Agregar(ClaveInstitucion clave);
}
