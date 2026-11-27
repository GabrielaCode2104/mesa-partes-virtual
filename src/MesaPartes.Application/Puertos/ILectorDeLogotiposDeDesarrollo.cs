namespace MesaPartes.Application.Puertos;

/// <summary>Logotipo leído del almacén de desarrollo: contenido, tipo de contenido y control de caché.</summary>
public sealed record LogotipoLeido(byte[] Contenido, string TipoDeContenido, string ControlDeCache);

/// <summary>
/// Lectura de los logotipos del almacén falso en memoria, solo para <c>Development</c> (T081, P060). Sin cuenta de Cloudflare no
/// hay dominio estático que los sirva: la API los entrega por <c>GET /dev/logotipos/{clave}</c> y el Worker los reenvía como
/// cualquier ruta de <c>/api</c>, de modo que la imagen sale del mismo origen que la interfaz. El adaptador de R2 no lo implementa.
/// </summary>
public interface ILectorDeLogotiposDeDesarrollo
{
    /// <summary>El logotipo guardado con esa clave, o <c>null</c> si no existe o la clave no es la de un logotipo.</summary>
    LogotipoLeido? Leer(string clave);
}
