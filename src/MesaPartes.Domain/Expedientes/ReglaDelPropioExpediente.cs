namespace MesaPartes.Domain.Expedientes;

/// <summary>
/// Persona del personal que mueve un expediente: su cuenta, el rol con que actúa, su área (nula si el rol no tiene área) y el
/// índice ciego de su DNI (nulo si su cuenta no lo tiene).
/// </summary>
public sealed record ActorDeGestion(Guid Id, string Rol, Guid? AreaId, string? DniIdx);

/// <summary>
/// Regla del propio expediente (FR-240, R-214): nadie del personal atiende, deriva, observa, aprueba, firma, notifica ni archiva
/// un expediente del que es solicitante o beneficiario. Compara los índices ciegos del DNI (misma clave de la institución), nunca
/// el DNI en claro; un índice vacío no coincide con nada.
/// </summary>
public static class ReglaDelPropioExpediente
{
    /// <summary>Si el expediente es propio del actor: es la cuenta solicitante o su DNI coincide con el del solicitante o el beneficiario.</summary>
    public static bool EsPropio(ActorDeGestion actor, Guid solicitanteId, string? solicitanteDniIdx, string? beneficiarioDniIdx)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (actor.Id == solicitanteId)
        {
            return true;
        }

        return !string.IsNullOrEmpty(actor.DniIdx)
            && (string.Equals(actor.DniIdx, solicitanteDniIdx, StringComparison.Ordinal)
                || string.Equals(actor.DniIdx, beneficiarioDniIdx, StringComparison.Ordinal));
    }
}
