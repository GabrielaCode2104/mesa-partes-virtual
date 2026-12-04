namespace MesaPartes.Domain.Expedientes;

/// <summary>
/// Persona del personal que mueve un expediente: su cuenta, el rol con que actúa, su área (nula si el rol no tiene área) y el
/// índice ciego de su DNI (nulo si su cuenta no lo tiene).
/// </summary>
public sealed record ActorDeGestion(Guid Id, string Rol, Guid? AreaId, string? DniIdx);

/// <summary>
/// Regla del propio expediente (FR-240, R-214): nadie del personal atiende, deriva, observa, aprueba, firma, notifica ni archiva
/// un expediente del que es solicitante o beneficiario. Esqueleto de T279: se implementa en T286.
/// </summary>
public static class ReglaDelPropioExpediente
{
    /// <summary>Si el expediente es propio del actor: es la cuenta solicitante o su DNI coincide con el del solicitante o el beneficiario.</summary>
    public static bool EsPropio(ActorDeGestion actor, Guid solicitanteId, string? solicitanteDniIdx, string? beneficiarioDniIdx)
        => throw new NotImplementedException("T286");
}
