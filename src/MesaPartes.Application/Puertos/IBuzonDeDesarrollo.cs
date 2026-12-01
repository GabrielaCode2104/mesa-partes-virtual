using MesaPartes.Application.Mensajeria;

namespace MesaPartes.Application.Puertos;

/// <summary>
/// Buzón donde los adaptadores falsos de correo y SMS dejan los mensajes (R-08). Solo existe en desarrollo y pruebas: le
/// permite a una persona o a una prueba leer un código de verificación sin proveedor.
/// </summary>
public interface IBuzonDeDesarrollo
{
    IReadOnlyList<MensajeCapturado> Mensajes { get; }

    void Limpiar();
}
