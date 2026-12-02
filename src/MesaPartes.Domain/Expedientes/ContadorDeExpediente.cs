using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Expedientes;

/// <summary>
/// Contador de expedientes por institución y año (FR-210, R-204; data-model.md <c>contadores_expediente.*</c>). En la base, el
/// siguiente número se toma con <c>INSERT ... ON CONFLICT DO UPDATE ... RETURNING</c> dentro de la transacción de presentación,
/// así que no hay huecos ni duplicados; esta clase expresa la misma regla en memoria. No se borra ni retrocede.
/// </summary>
public class ContadorDeExpediente : IPerteneceAInstitucion
{
    public Guid InstitucionId { get; set; }

    public int Anio { get; set; }

    /// <summary>Último número entregado en el año (0 si todavía no hay ninguno).</summary>
    public int Ultimo { get; set; }

    public static ContadorDeExpediente Nuevo(Guid institucionId, int anio) => new() { InstitucionId = institucionId, Anio = anio };

    /// <summary>Entrega el número siguiente; pasado el 999 999 del año lanza una excepción sin cambiar nada.</summary>
    public NumeroDeExpediente Siguiente()
    {
        if (Ultimo >= NumeroDeExpediente.NumeroMaximo)
        {
            throw new InvalidOperationException($"La institución agotó los números de expediente de {Anio}.");
        }

        Ultimo++;
        return NumeroDeExpediente.Crear(Anio, Ultimo);
    }
}
