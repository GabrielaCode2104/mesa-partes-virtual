using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Identidad;

/// <summary>
/// Constancia de que una cuenta aceptó la versión exacta de un texto legal (T093, FR-015): una fila por texto, con la fecha y la
/// hora. Es de solo inserción: una cuenta con casilla tiene las tres aceptaciones.
/// </summary>
public class Aceptacion : IPerteneceAInstitucion
{
    public Guid Id { get; set; }

    public Guid InstitucionId { get; set; }

    public Guid UsuarioId { get; set; }

    public Guid TextoLegalId { get; set; }

    public DateTimeOffset AceptadaEn { get; set; }

    /// <summary>Las tres aceptaciones del registro, en el orden de los textos; todas deben estar dadas.</summary>
    public static IReadOnlyList<Aceptacion> DeRegistro(Guid institucionId, Guid usuarioId, AceptacionesDeRegistro aceptadas, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(aceptadas);
        var ids = new[] { aceptadas.TerminosNotificacionId, aceptadas.DatosPersonalesId, aceptadas.DeclaracionJuradaId };
        if (ids.Any(id => id is null))
        {
            throw new ArgumentException("Faltan aceptaciones: no se puede registrar una cuenta sin las tres.", nameof(aceptadas));
        }

        return
        [
            .. ids.Select(id => new Aceptacion
            {
                Id = Guid.CreateVersion7(), InstitucionId = institucionId, UsuarioId = usuarioId, TextoLegalId = id!.Value, AceptadaEn = ahora,
            }),
        ];
    }
}
