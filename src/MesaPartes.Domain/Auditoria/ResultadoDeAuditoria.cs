namespace MesaPartes.Domain.Auditoria;

/// <summary>Resultado de la acción auditada: tuvo éxito o fue rechazada o falló.</summary>
public static class ResultadoDeAuditoria
{
    public const string Exito = "exito";

    public const string Fallo = "fallo";

    public static IReadOnlyList<string> Todos { get; } = [Exito, Fallo];

    public static bool EsValido(string? resultado) => resultado is Exito or Fallo;
}
