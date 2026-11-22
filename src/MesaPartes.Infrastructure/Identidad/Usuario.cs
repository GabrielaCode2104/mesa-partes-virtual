using Microsoft.AspNetCore.Identity;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Usuario de Identity (provisional, T026). El nombre de usuario es el DNI. <c>InstitucionId</c> nulo
/// identifica al superadministrador (contexto de plataforma).
/// </summary>
public class Usuario : IdentityUser<Guid>
{
    public Guid? InstitucionId { get; set; }

    [ProtectedPersonalData]
    public string? Nombres { get; set; }
}
