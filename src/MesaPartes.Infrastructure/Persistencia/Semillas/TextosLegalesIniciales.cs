using MesaPartes.Domain.Legal;

namespace MesaPartes.Infrastructure.Persistencia.Semillas;

/// <summary>
/// Textos legales PROVISIONALES de la versión 1 (T095, FR-015). Permiten recorrer el registro de punta a punta mientras la persona
/// responsable redacta y aprueba los definitivos (T096, tarea manual): cuando estén aprobados se publican como la versión 2 de cada
/// tipo (una versión publicada no se modifica) y las cuentas ya registradas conservan la constancia de la versión que aceptaron.
/// Enmienda 31 (T479): la versión 1 es provisional y se corrigió en su lugar para quitar el celular como medio de verificación o de
/// aviso (enmienda 30); <see cref="SentenciasDeActualizacion"/> lo aplica a las bases que ya la tenían.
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
            "Acepto que la institución me notifique en mi casilla electrónica, con alertas a mi correo electrónico, conforme a la Ley 31736. " +
            "Entiendo que las notificaciones depositadas en mi casilla se consideran recibidas y que debo revisarla con regularidad."),
        new(
            Guid.Parse("0197b000-0000-7000-8000-000000000002"), TextoLegal.TipoDatosPersonales,
            "Tratamiento de datos personales",
            AvisoProvisional +
            "Autorizo el tratamiento de mis datos personales, que son el DNI, los nombres y el correo, y el celular de contacto (opcional) si decido registrarlo. " +
            "La institución los trata conforme a la Ley 29733, solo para registrar mi casilla, notificarme y atender mis trámites."),
        new(
            Guid.Parse("0197b000-0000-7000-8000-000000000003"), TextoLegal.TipoDeclaracionJurada,
            "Declaración jurada de veracidad y mayoría de edad",
            AvisoProvisional +
            "Declaro bajo juramento que los datos que he registrado son verídicos y que soy mayor de edad."),
    ];

    /// <summary>
    /// Una sentencia por texto que deja el contenido y la huella de la versión 1 como los de <see cref="Version1"/>. Es idempotente:
    /// en una base nueva repite lo sembrado. La aplicación no puede escribir <c>textos_legales</c>, así que se ejecuta con la migración.
    /// </summary>
    public static IReadOnlyList<string> SentenciasDeActualizacion() =>
    [
        .. Version1.Select(texto =>
            $"UPDATE textos_legales SET contenido = {Literal(texto.Contenido)}, " +
            $"contenido_hash = encode(sha256(convert_to({Literal(texto.Contenido)}, 'UTF8')), 'hex') " +
            $"WHERE version = 1 AND id = '{texto.Id}';"),
    ];

    private static string Literal(string texto) => "'" + texto.Replace("'", "''", StringComparison.Ordinal) + "'";
}
