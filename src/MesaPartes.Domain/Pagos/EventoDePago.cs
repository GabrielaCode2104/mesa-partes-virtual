using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Pagos;

/// <summary>Resultado de procesar una notificación válida (data-model.md <c>eventos_pago.resultado</c>).</summary>
public static class ResultadoDeEventoDePago
{
    public const string Aplicado = "aplicado";
    public const string Duplicado = "duplicado";
    public const string Ignorado = "ignorado";
    public const string Discrepancia = "discrepancia";
    public const string ErrorConsulta = "error_consulta";

    public static readonly IReadOnlyList<string> Todos = [Aplicado, Duplicado, Ignorado, Discrepancia, ErrorConsulta];
}

/// <summary>
/// Notificación válida recibida (R-202; data-model.md <c>eventos_pago.*</c>, de solo inserción). Su clave única
/// <c>(institucion_id, orden_id, x_request_id)</c> es la primera capa de la idempotencia. No guarda el cuerpo del mensaje ni datos
/// del pagador.
/// </summary>
public sealed class EventoDePago : IPerteneceAInstitucion
{
    public Guid Id { get; init; }

    public Guid InstitucionId { get; init; }

    public string OrdenId { get; init; } = string.Empty;

    public string XRequestId { get; init; } = string.Empty;

    public string Resultado { get; init; } = string.Empty;

    public DateTimeOffset RecibidoEn { get; init; }

    public static EventoDePago Registrar(Guid institucionId, string ordenId, string xRequestId, string resultado, DateTimeOffset ahora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ordenId);
        ArgumentException.ThrowIfNullOrWhiteSpace(xRequestId);
        if (!ResultadoDeEventoDePago.Todos.Contains(resultado))
        {
            throw new ArgumentException($"Resultado de evento desconocido: {resultado}.", nameof(resultado));
        }

        return new EventoDePago
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = institucionId,
            OrdenId = ordenId,
            XRequestId = xRequestId,
            Resultado = resultado,
            RecibidoEn = ahora,
        };
    }
}
