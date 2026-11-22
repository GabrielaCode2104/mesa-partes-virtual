namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Institución activa visible para el protector y el normalizador de Identity. Es ambiental (AsyncLocal) porque
/// <c>ILookupProtector</c> e <c>ILookupNormalizer</c> no reciben contexto, y porque el modelo de EF Core se guarda
/// en caché con el protector de la primera solicitud: un servicio con ámbito de solicitud quedaría fijado a esa
/// primera institución. Hallazgo de T026 para T027.
/// <c>null</c> significa contexto de plataforma (superadministrador).
/// </summary>
public static class InstitucionAmbiental
{
    private static readonly AsyncLocal<Guid?> Actual = new();

    public static Guid? InstitucionId => Actual.Value;

    /// <summary>Identificador usado cuando no hay institución (contexto de plataforma).</summary>
    public static Guid IdEfectivo => Actual.Value ?? Guid.Empty;

    public static void Establecer(Guid? institucionId) => Actual.Value = institucionId;
}
