using Microsoft.AspNetCore.Identity;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// <see cref="ILookupNormalizer"/> que no transforma el valor: el nombre de usuario de Identity ya es el índice
/// ciego del DNI, calculado antes de llamar a Identity. El normalizador por defecto lo pasaría a mayúsculas y
/// destruiría el índice (base64url distingue mayúsculas).
/// </summary>
public sealed class NormalizadorSinCambios : ILookupNormalizer
{
    public string? NormalizeName(string? name) => name;

    public string? NormalizeEmail(string? email) => email;
}
