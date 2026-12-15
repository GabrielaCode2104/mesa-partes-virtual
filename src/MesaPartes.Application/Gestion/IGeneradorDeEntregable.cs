namespace MesaPartes.Application.Gestion;

/// <summary>
/// Genera el PDF entregable de la respuesta (T496, FR-316, FR-326, R-234): las páginas del original más una hoja de firma con la
/// etiqueta de la firma y la leyenda de firma electrónica simple. No modifica el original: devuelve un documento nuevo, que quien
/// llama guarda cifrado con su propia huella. Si no puede generarlo lanza <see cref="Puertos.AlmacenamientoNoDisponibleException"/>
/// y la API responde <c>503</c>, sin depositar nada.
/// </summary>
public interface IGeneradorDeEntregable
{
    /// <param name="original">El PDF firmado, tal como está en el almacén.</param>
    /// <param name="etiqueta">La etiqueta congelada al firmar (T495).</param>
    /// <param name="titulo">Título del documento, que va en sus metadatos junto con el idioma <c>es-PE</c>.</param>
    /// <param name="nombreDeLaInstitucion">Encabezado de la página final con solo el sello, cuando el sello no cabe (T516, FR-327).</param>
    Task<byte[]> GenerarAsync(
        ReadOnlyMemory<byte> original, EtiquetaDeFirmaVista etiqueta, string titulo, string nombreDeLaInstitucion, CancellationToken cancelacion);
}
