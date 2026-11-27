using MesaPartes.Domain.Legal;

namespace MesaPartes.Infrastructure.Persistencia.Semillas;

/// <summary>
/// Textos legales PROVISIONALES de la versión 1 (T095, FR-015). Permiten recorrer el registro de punta a punta mientras la persona
/// responsable redacta y aprueba los definitivos (T096, tarea manual): cuando estén aprobados se publican como la versión 2 de cada
/// tipo (una versión publicada no se modifica) y las cuentas ya registradas conservan la constancia de la versión que aceptaron.
/// </summary>
public static class TextosLegalesIniciales
{
    /// <summary>Marca visible de que el texto no es el definitivo.</summary>
    public const string AvisoProvisional = "TEXTO PROVISIONAL, PENDIENTE DE APROBACIÓN LEGAL. ";

    public sealed record Semilla(Guid Id, string Tipo, string Titulo, string Contenido);

    public static readonly IReadOnlyList<Semilla> Version1 =
    [
        new(
            Guid.Parse("0197b000-0000-7000-8000-000000000001"), TextoLegal.TipoTerminosNotificacion,
            "Términos de notificación electrónica",
            AvisoProvisional +
            "Acepto que la institución me notifique en mi casilla electrónica, con alertas a mi correo y a mi celular, conforme a la Ley 31736. " +
            "Entiendo que las notificaciones depositadas en mi casilla se consideran recibidas y que debo revisarla con regularidad."),
        new(
            Guid.Parse("0197b000-0000-7000-8000-000000000002"), TextoLegal.TipoDatosPersonales,
            "Tratamiento de datos personales",
            AvisoProvisional +
            "Autorizo el tratamiento de mis datos personales (DNI, nombres, correo y celular) por la institución, conforme a la Ley 29733, " +
            "solo para registrar mi casilla, notificarme y atender mis trámites."),
        new(
            Guid.Parse("0197b000-0000-7000-8000-000000000003"), TextoLegal.TipoDeclaracionJurada,
            "Declaración jurada de veracidad y mayoría de edad",
            AvisoProvisional +
            "Declaro bajo juramento que los datos que he registrado son verídicos y que soy mayor de edad."),
    ];
}
