using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Invitaciones;

/// <summary>
/// Invitación de activación del personal y del primer administrador de una institución (T037, FR-001, FR-028,
/// FR-048). Contiene nombres y correo cifrados, el rol y el área, el hash del token de un solo uso y su vigencia de
/// 72 horas. El token nunca se guarda en claro. Es un contenedor de datos; las reglas llegan con T065.
/// </summary>
public class Invitacion : IPerteneceAInstitucion
{
    public const string RolMesaPartes = "mesa_partes";

    public const string RolResponsableArea = "responsable_area";

    public const string RolDirector = "director";

    public const string RolAdministradorInstitucion = "administrador_institucion";

    public Guid Id { get; set; }

    public Guid InstitucionId { get; set; }

    /// <summary>Cuenta existente a la que se agrega el perfil de personal, si el correo coincide (FR-048).</summary>
    public Guid? UsuarioId { get; set; }

    /// <summary>Nombres de la persona invitada, cifrados.</summary>
    public byte[] Nombres { get; set; } = [];

    /// <summary>Correo de la persona invitada, cifrado.</summary>
    public byte[] Correo { get; set; } = [];

    /// <summary>
    /// Nombres en claro: no se guardan. El interceptor de cifrado los cifra en <see cref="Nombres"/> al guardar y los
    /// vuelve a llenar al leer (T043).
    /// </summary>
    public string? NombresEnClaro { get; set; }

    /// <summary>Correo en claro: no se guarda. Se cifra en <see cref="Correo"/> y de él sale <see cref="CorreoIdx"/> (T043).</summary>
    public string? CorreoEnClaro { get; set; }

    /// <summary>Índice ciego del correo, para buscar la cuenta existente sin descifrar.</summary>
    public string CorreoIdx { get; set; } = string.Empty;

    /// <summary>Uno de los cuatro roles de esta clase.</summary>
    public string Rol { get; set; } = string.Empty;

    /// <summary>Área del personal; obligatoria para <see cref="RolResponsableArea"/> (sin clave foránea hasta T09x).</summary>
    public Guid? AreaId { get; set; }

    /// <summary>Hash del token de un solo uso; el token viaja en el fragmento de la URL y nunca se guarda.</summary>
    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset ExpiraEn { get; set; }

    /// <summary>Instante de la activación; nulo mientras no se haya usado.</summary>
    public DateTimeOffset? UsadaEn { get; set; }

    /// <summary>Cuenta que creó la invitación (superadministrador o administrador de la institución).</summary>
    public Guid CreadaPor { get; set; }
}
