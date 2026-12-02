namespace MesaPartes.Application.Puertos;

/// <summary>
/// Almacén de los documentos adjuntos (FR-214, R-205). Todo adaptador cifra el contenido con AES-256-GCM antes de guardarlo, con
/// la clave de la institución y los datos asociados <c>institucion|adjuntos|contenido|id</c>: un objeto copiado a otro adjunto o a
/// otra institución no se descifra. No hay URL firmadas ni acceso público: el contenido solo sale descifrado por la API.
/// </summary>
public interface IAlmacenDeDocumentos
{
    /// <summary>Cifra y guarda el contenido con la clave de objeto del adjunto (que no tiene datos personales).</summary>
    Task GuardarAsync(Guid institucionId, Guid adjuntoId, string claveObjeto, ReadOnlyMemory<byte> contenido, CancellationToken cancelacion);

    /// <summary>Lee y descifra el contenido; nulo si el objeto no existe.</summary>
    Task<byte[]?> LeerAsync(Guid institucionId, Guid adjuntoId, string claveObjeto, CancellationToken cancelacion);

    /// <summary>Elimina el objeto; eliminar uno inexistente no falla.</summary>
    Task EliminarAsync(string claveObjeto, CancellationToken cancelacion);
}
