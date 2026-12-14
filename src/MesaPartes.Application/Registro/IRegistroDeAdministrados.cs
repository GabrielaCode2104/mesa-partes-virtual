using MesaPartes.Application.Autenticacion;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Identidad;

namespace MesaPartes.Application.Registro;

/// <summary>Texto legal vigente que la persona acepta al registrarse (esquema <c>TextoLegal</c> del contrato, FR-015).</summary>
public sealed record TextoLegalVigente(Guid Id, string Tipo, int Version, string Titulo, string Contenido);

/// <summary>
/// Datos de <c>POST /registro</c>; todo puede faltar y la regla lo rechaza con su código (FR-007, FR-008, FR-015). El celular es el
/// de contacto, opcional y sin verificar (enmienda 30).
/// </summary>
public sealed record SolicitudDeRegistro(
    string? Dni, string? Nombres, string? Correo, string? Celular, string? Contrasena, AceptacionesDeRegistro? Aceptaciones);

/// <summary>Datos del primer paso del registro (esquema <c>ValidarDatosDeRegistro</c>, FR-049); todo puede faltar y la regla lo rechaza.</summary>
public sealed record DatosDelPrimerPaso(string? Dni, string? Nombres, string? Correo, string? Celular);

/// <summary>Esquema <c>RegistroIniciado</c>: el correo enmascarado y los segundos que faltan para poder reenviar el código.</summary>
public sealed record RegistroIniciado(Guid RegistroId, string CorreoEnmascarado, int ReenviarEnSegundos);

/// <summary>
/// Registro de un administrado en la institución del subdominio (T095, FR-007 a FR-015, FR-038, FR-039). <c>IniciarAsync</c> valida,
/// guarda un registro pendiente (1 hora) y envía un código al correo (enmienda 30: solo ese, con el canal SMS encendido o apagado);
/// <c>VerificarAsync</c> lo comprueba y, en una transacción, crea la cuenta, la casilla y las tres aceptaciones y abre la sesión;
/// <c>ReenviarAsync</c> emite un código nuevo sin repetir los datos.
/// </summary>
public interface IRegistroDeAdministrados
{
    /// <summary>Los tres textos legales vigentes (la versión más alta de cada tipo).</summary>
    Task<IReadOnlyList<TextoLegalVigente>> ListarTextosAsync(CancellationToken cancelacion);

    /// <summary>
    /// Primer paso (FR-049, P070): comprueba el formato y que el DNI y el correo no tengan ya una cuenta, sin crear nada. Si el DNI
    /// ya tiene cuenta avisa por correo al titular (como máximo una vez por hora) y audita el intento sin el DNI ni el correo.
    /// Errores: <c>validacion</c>, <c>dni_ya_registrado</c> y <c>correo_no_disponible</c>.
    /// </summary>
    Task<Resultado> ValidarDatosAsync(DatosDelPrimerPaso datos, string? direccionIp, CancellationToken cancelacion);

    /// <summary>
    /// Errores: <c>validacion</c>, <c>aceptacion_requerida</c>, <c>contrasena_insegura</c>, <c>dni_ya_registrado</c> y
    /// <c>correo_no_disponible</c> (409, sin datos del titular) y <c>demasiadas_solicitudes</c>.
    /// </summary>
    Task<Resultado<RegistroIniciado>> IniciarAsync(SolicitudDeRegistro solicitud, string? direccionIp, CancellationToken cancelacion);

    /// <summary>Errores: <c>codigo_invalido</c>, <c>codigo_vencido</c> e <c>intentos_agotados</c>; un registro inexistente responde <c>codigo_invalido</c>.</summary>
    Task<Resultado<InicioDeSesion>> VerificarAsync(Guid registroId, string? codigoCorreo, string? direccionIp, CancellationToken cancelacion);

    /// <summary>
    /// Devuelve los segundos que faltan para el siguiente reenvío. Falla con <c>demasiadas_solicitudes</c> antes de la espera mínima y
    /// con <c>validacion</c> si el canal no es <c>correo</c> (enmienda 30).
    /// </summary>
    Task<Resultado<int>> ReenviarAsync(Guid registroId, string canal, CancellationToken cancelacion);
}

/// <summary>Estado de la casilla de una cuenta (esquema <c>Casilla</c> del contrato); en el módulo 1 no tiene contenido (FR-016).</summary>
public sealed record DatosDeCasilla(string Estado, DateTimeOffset ActivadaEn);

/// <summary>Casilla electrónica del titular (T095, FR-016, FR-017): solo la lee la cuenta dueña, dentro de su institución.</summary>
public interface ICasillas
{
    /// <summary>Falla con <c>sin_casilla</c> (403) si la cuenta no tiene perfil de administrado.</summary>
    Task<Resultado<DatosDeCasilla>> ObtenerAsync(Guid usuarioId, CancellationToken cancelacion);

    /// <summary>
    /// Activa el perfil de administrado de una cuenta de personal (T125, FR-010): exige las tres aceptaciones vigentes y crea la casilla y
    /// las aceptaciones con su auditoría. Errores: <c>aceptacion_requerida</c> (422) y <c>casilla_existente</c> (409).
    /// </summary>
    Task<Resultado<DatosDeCasilla>> ActivarAsync(
        Guid usuarioId, MesaPartes.Domain.Identidad.AceptacionesDeRegistro? aceptaciones, string? direccionIp, CancellationToken cancelacion);
}
