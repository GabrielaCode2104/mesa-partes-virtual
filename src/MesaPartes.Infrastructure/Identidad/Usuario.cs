using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Usuario de Identity (provisional, T026). Identity se usa solo para contraseña, bloqueo, TOTP y códigos de
/// recuperación. El nombre de usuario y su versión normalizada son el índice ciego del DNI (una sola columna,
/// <c>dni_idx</c>); <c>Email</c> y <c>PhoneNumber</c> de Identity no se usan ni tienen columna. Los datos personales
/// viven en columnas propias <c>byte[]</c> cifradas con AES-256-GCM y datos asociados completos; el identificador
/// de la fila (UUID v7) lo genera la aplicación antes de guardar. <c>InstitucionId</c> nulo identifica al
/// superadministrador.
/// </summary>
public class Usuario : IdentityUser<Guid>
{
    public Guid? InstitucionId { get; set; }

    /// <summary>Índice ciego del DNI: el nombre de usuario es el mismo valor que <c>dni_idx</c>.</summary>
    public override string? UserName
    {
        get => NormalizedUserName;
        set => NormalizedUserName = value;
    }

    /// <summary>Índice ciego del correo (único por institución).</summary>
    public string? CorreoIdx { get; set; }

    public byte[]? DniCifrado { get; set; }

    public byte[]? CorreoCifrado { get; set; }

    public byte[]? CelularCifrado { get; set; }

    public byte[]? NombresCifrado { get; set; }

    public byte[]? ClaveAutenticadorCifrada { get; set; }

    /// <summary>Datos en claro: no se guardan; el interceptor los cifra al guardar y los descifra al leer.</summary>
    [NotMapped]
    public string? Dni { get; set; }

    [NotMapped]
    public string? Correo { get; set; }

    [NotMapped]
    public string? Celular { get; set; }

    [NotMapped]
    public string? Nombres { get; set; }
}
