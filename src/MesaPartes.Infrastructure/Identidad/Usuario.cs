using System.ComponentModel.DataAnnotations.Schema;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Identity;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Cuenta de acceso (T035, <c>data-model.md</c> «usuarios»). Identity se usa solo para contraseña, bloqueo, TOTP y
/// códigos de recuperación. El nombre de usuario y su versión normalizada son el índice ciego del DNI (una sola
/// columna, <c>dni_idx</c>); <c>Email</c> y <c>PhoneNumber</c> de Identity no se usan ni tienen columna. Los datos
/// personales viven en columnas propias <c>byte[]</c> cifradas con AES-256-GCM y datos asociados completos; el
/// identificador de la fila (UUID v7) lo genera la aplicación antes de guardar. <c>InstitucionId</c> nulo identifica
/// al superadministrador (ámbito de plataforma).
/// </summary>
/// <remarks>
/// No implementa <c>IPerteneceAInstitucion</c>: su institución es opcional (<see cref="IConInstitucionOpcional"/>), así
/// que su filtro global distingue el ámbito de plataforma. Vive en Infrastructure porque hereda de
/// <see cref="IdentityUser{TKey}"/>; Domain no depende de Identity.
/// </remarks>
public class Usuario : IdentityUser<Guid>, IConInstitucionOpcional
{
    public const string EstadoActivo = "activo";
    public const string EstadoDeBaja = "de_baja";

    public Guid? InstitucionId { get; set; }

    /// <summary>Índice ciego del DNI: el nombre de usuario es el mismo valor que <c>dni_idx</c>.</summary>
    public override string? UserName
    {
        get => NormalizedUserName;
        set => NormalizedUserName = value;
    }

    /// <summary>
    /// El bloqueo por intentos fallidos siempre está habilitado (FR-018): no hay columna, es una constante del modelo.
    /// </summary>
    public override bool LockoutEnabled
    {
        get => true;
        set { }
    }

    /// <summary>Índice ciego del correo (único por institución).</summary>
    public string? CorreoIdx { get; set; }

    public byte[]? DniCifrado { get; set; }

    public byte[]? CorreoCifrado { get; set; }

    public byte[]? CelularCifrado { get; set; }

    public byte[]? NombresCifrado { get; set; }

    public byte[]? ClaveAutenticadorCifrada { get; set; }

    public bool CorreoVerificado { get; set; }

    public bool CelularVerificado { get; set; }

    /// <summary>Último paso de tiempo TOTP aceptado; nulo mientras no se haya aceptado ningún código (FR-023).</summary>
    public long? UltimoPasoTotp { get; set; }

    /// <summary><see cref="EstadoActivo"/> o <see cref="EstadoDeBaja"/>. El bloqueo temporal no cambia el estado.</summary>
    public string Estado { get; set; } = EstadoActivo;

    /// <summary>Solo con <see cref="InstitucionId"/> nulo.</summary>
    public bool EsSuperadministrador { get; set; }

    public DateTimeOffset? ContrasenaCambiadaEn { get; set; }

    public DateTimeOffset CreadoEn { get; set; }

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
