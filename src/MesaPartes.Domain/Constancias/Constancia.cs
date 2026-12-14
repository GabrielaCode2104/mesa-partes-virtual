using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Expedientes;

namespace MesaPartes.Domain.Constancias;

/// <summary>Tipos de constancia (FR-211, FR-225, FR-244; data-model.md <c>constancias.tipo</c>).</summary>
public static class TipoDeConstancia
{
    public const string Presentacion = "presentacion";
    public const string Pago = "pago";
    public const string Notificacion = "notificacion";
}

/// <summary>
/// Contenido de una constancia (R-206): tipo, número del expediente, fecha y hora, institución, trámite, monto (solo en la de
/// pago) y código de verificación. No lleva datos personales. Su forma canónica es un JSON con las claves en este orden fijo y la
/// fecha en UTC al segundo; la huella es el SHA-256 de ese texto en UTF-8. La institución se llama <see cref="Institucion"/> y no
/// <c>InstitucionId</c> porque este valor no es una entidad: no se guarda ni se filtra por institución (reglas de arquitectura).
/// </summary>
public sealed record ContenidoDeConstancia(
    string Tipo, NumeroDeExpediente Numero, DateTimeOffset EmitidaEn, Guid Institucion, string Tramite, Dinero? Monto, string Codigo,
    DateTimeOffset? SurteEfectoEn = null, string? EtiquetaDeFirma = null)
{
    private static readonly JsonWriterOptions Opciones = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Representación canónica y estable del contenido.</summary>
    public string Canonico()
    {
        using var memoria = new MemoryStream();
        using (var escritor = new Utf8JsonWriter(memoria, Opciones))
        {
            escritor.WriteStartObject();
            escritor.WriteString("tipo", Tipo);
            escritor.WriteString("numero", Numero.ToString());
            escritor.WriteString("emitidaEn", EmitidaEn.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
            escritor.WriteString("institucionId", Institucion.ToString("D"));
            escritor.WriteString("tramite", Tramite);
            if (Monto is { } monto)
            {
                escritor.WriteString("monto", monto.ToString());
                escritor.WriteString("moneda", Dinero.Moneda);
            }

            // Enmienda 20 (FR-250, FR-294): la constancia de notificación dice cuándo surte efecto.
            if (SurteEfectoEn is { } efecto)
            {
                escritor.WriteString("surteEfectoEn", efecto.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
            }

            // T495 (FR-326): la constancia de la respuesta repite la etiqueta de firma; sin etiqueta el contenido no cambia.
            if (EtiquetaDeFirma is not null)
            {
                escritor.WriteString("etiquetaDeFirma", EtiquetaDeFirma);
            }

            escritor.WriteString("codigo", Codigo);
            escritor.WriteEndObject();
        }

        return Encoding.UTF8.GetString(memoria.ToArray());
    }

    /// <summary>SHA-256 del contenido canónico, en hexadecimal en minúsculas.</summary>
    public string Huella() => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Canonico())));
}

/// <summary>
/// Constancia emitida (data-model.md <c>constancias.*</c>, de solo inserción): guarda el tipo, el código, la huella del contenido,
/// la referencia (el pago o la notificación, si corresponde) y la fecha; no guarda el contenido ni datos personales.
/// </summary>
public sealed class Constancia : IPerteneceAInstitucion
{
    public Guid Id { get; init; }

    public Guid InstitucionId { get; init; }

    public Guid ExpedienteId { get; init; }

    public string Tipo { get; init; } = string.Empty;

    public string Codigo { get; init; } = string.Empty;

    public string ContenidoHash { get; init; } = string.Empty;

    public Guid? ReferenciaId { get; init; }

    public DateTimeOffset EmitidaEn { get; init; }

    /// <summary>Emite la constancia del contenido indicado.</summary>
    public static Constancia Emitir(Guid institucionId, Guid expedienteId, ContenidoDeConstancia contenido, Guid? referenciaId)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        return new Constancia
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = institucionId,
            ExpedienteId = expedienteId,
            Tipo = contenido.Tipo,
            Codigo = contenido.Codigo,
            ContenidoHash = contenido.Huella(),
            ReferenciaId = referenciaId,
            EmitidaEn = contenido.EmitidaEn,
        };
    }
}
