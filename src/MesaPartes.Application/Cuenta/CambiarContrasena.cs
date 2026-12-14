using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Cuenta;

/// <summary>
/// Datos de la cuenta propia para la pantalla «Mi cuenta» (T112, esquema <c>Cuenta</c> del contrato). El DNI, el correo y el
/// celular van enmascarados; nunca se devuelven completos. Sin celular (enmienda 30: es opcional), <c>CelularEnmascarado</c> es nulo. <c>AreaNombre</c> es el área del perfil de personal activo de la
/// institución (T168, P080); es nulo si la persona no es personal o no tiene área.
/// </summary>
public sealed record DatosDeCuenta(
    string DniEnmascarado,
    string Nombres,
    string CorreoEnmascarado,
    string? CelularEnmascarado,
    bool CorreoVerificado,
    bool CelularVerificado,
    DateTimeOffset? ContrasenaCambiadaEn,
    bool SegundoFactorActivo,
    bool SegundoFactorObligatorio,
    IReadOnlyList<string> Roles,
    string? AreaNombre = null,
    bool TieneCasilla = false);

/// <summary>Casos de uso de la cuenta propia (T112, FR-045).</summary>
public interface ICuenta
{
    /// <summary>La cuenta de la sesión; <paramref name="rol"/> es el rol con el que abrió la sesión.</summary>
    Task<Resultado<DatosDeCuenta>> ObtenerAsync(Guid usuarioId, string rol, CancellationToken cancelacion);

    /// <summary>
    /// Cambia la contraseña. Exige la contraseña actual y, si el segundo factor está activo, un código de la aplicación
    /// autenticadora. Si todo es correcto cierra las demás sesiones (no la actual), avisa al correo y deja el evento en la auditoría;
    /// si algo falla no cambia, no cierra ni avisa nada. Errores: <c>credenciales_invalidas</c>, <c>codigo_invalido</c> y
    /// <c>contrasena_insegura</c>.
    /// </summary>
    Task<Resultado> CambiarContrasenaAsync(
        Guid usuarioId, Guid sesionId, string contrasenaActual, string contrasenaNueva, string? codigoSegundoFactor,
        string? direccionIp, CancellationToken cancelacion);
}

/// <summary>Piezas puras de la cuenta propia.</summary>
public static class ReglasDeCuenta
{
    /// <summary><c>****2912</c>: solo los cuatro últimos dígitos.</summary>
    public static string EnmascararDni(string dni)
    {
        ArgumentNullException.ThrowIfNull(dni);
        return dni.Length <= 4 ? new string('*', dni.Length) : new string('*', dni.Length - 4) + dni[^4..];
    }
}
