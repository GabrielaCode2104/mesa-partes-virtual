using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Invitaciones;

/// <summary>
/// Invitación de un superadministrador (T065, FR-044, P026). Es una entidad de plataforma: no tiene institución y por eso no
/// es <see cref="IPerteneceAInstitucion"/>; solo se lee y se escribe en el contexto de plataforma (<see cref="IDePlataforma"/>).
/// Nombres y correo van cifrados con la clave de plataforma; el token solo existe como hash.
/// </summary>
public class InvitacionPlataforma : IDePlataforma
{
    public Guid Id { get; set; }

    /// <summary>Nombres cifrados.</summary>
    public byte[] Nombres { get; set; } = [];

    /// <summary>Correo cifrado.</summary>
    public byte[] Correo { get; set; } = [];

    /// <summary>Nombres en claro: no se guardan; el interceptor de cifrado los cifra en <see cref="Nombres"/>.</summary>
    public string? NombresEnClaro { get; set; }

    /// <summary>Correo en claro: no se guarda; se cifra en <see cref="Correo"/>.</summary>
    public string? CorreoEnClaro { get; set; }

    /// <summary>Índice ciego del correo con la clave de plataforma.</summary>
    public string CorreoIdx { get; set; } = string.Empty;

    /// <summary>Hash del token de un solo uso; el token viaja en el fragmento de la URL y nunca se guarda.</summary>
    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset ExpiraEn { get; set; }

    /// <summary>Instante de la activación; nulo mientras no se haya usado.</summary>
    public DateTimeOffset? UsadaEn { get; set; }

    /// <summary>Cuenta de superadministrador creada al activar la invitación.</summary>
    public Guid? UsuarioId { get; set; }

    public DateTimeOffset CreadaEn { get; set; }
}
