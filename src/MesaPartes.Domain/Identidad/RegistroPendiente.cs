using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Identidad;

/// <summary>
/// Registro de un administrado que todavía no verificó su correo y su celular (T093, FR-007 a FR-013). Guarda los datos cifrados, el
/// hash de la contraseña y las versiones de los textos aceptados, y expira a la hora. No reserva el DNI ni el correo reales: la
/// unicidad (FR-010, FR-038) se aplica sobre las cuentas, de modo que quien teclee el DNI de otra persona no puede bloquearlo.
/// Se convierte en cuenta y casilla en una sola transacción al verificar ambos códigos.
/// </summary>
public class RegistroPendiente : IPerteneceAInstitucion
{
    /// <summary>Un registro pendiente vive una hora.</summary>
    public static readonly TimeSpan Vigencia = TimeSpan.FromHours(1);

    public Guid Id { get; set; }

    public Guid InstitucionId { get; set; }

    /// <summary>Índice ciego del DNI (el mismo valor que el nombre de usuario de la cuenta).</summary>
    public string DniIdx { get; set; } = string.Empty;

    /// <summary>Índice ciego del correo.</summary>
    public string CorreoIdx { get; set; } = string.Empty;

    /// <summary>DNI, nombres, correo y celular, cifrados (el interceptor de cifrado llena y lee <see cref="DatosEnClaro"/>, T043).</summary>
    public byte[] Datos { get; set; } = [];

    /// <summary>Datos en claro (texto serializado): no se guardan.</summary>
    public string? DatosEnClaro { get; set; }

    /// <summary>Hash de la contraseña con el algoritmo de Identity; la contraseña nunca se guarda.</summary>
    public string ContrasenaHash { get; set; } = string.Empty;

    public Guid TerminosNotificacionId { get; set; }

    public Guid DatosPersonalesId { get; set; }

    public Guid DeclaracionJuradaId { get; set; }

    public DateTimeOffset CreadoEn { get; set; }

    public DateTimeOffset ExpiraEn { get; set; }

    public static RegistroPendiente Crear(
        Guid institucionId, string dniIdx, string correoIdx, Guid terminosId, Guid datosPersonalesId, Guid declaracionJuradaId,
        string contrasenaHash, DateTimeOffset ahora)
        => new()
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = institucionId,
            DniIdx = dniIdx,
            CorreoIdx = correoIdx,
            TerminosNotificacionId = terminosId,
            DatosPersonalesId = datosPersonalesId,
            DeclaracionJuradaId = declaracionJuradaId,
            ContrasenaHash = contrasenaHash,
            CreadoEn = ahora,
            ExpiraEn = ahora + Vigencia,
        };

    public bool EstaVigente(DateTimeOffset ahora) => ahora < ExpiraEn;
}
