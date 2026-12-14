using System.Text.Json.Serialization;

namespace MesaPartes.Api.Contratos;

/// <summary>Versiones aceptadas de los tres textos legales (esquema <c>Aceptaciones</c>); un valor ausente es una aceptación no dada.</summary>
public sealed record AceptacionesSolicitud(Guid? TerminosNotificacionId, Guid? DatosPersonalesId, Guid? DeclaracionJuradaId);

/// <summary>
/// Cuerpo de <c>POST /registro</c> (esquema <c>IniciarRegistro</c>). Los campos no llevan validación por atributos: el servicio responde
/// con el código del contrato (<c>validacion</c>, <c>aceptacion_requerida</c>, <c>contrasena_insegura</c>…) y no revela nada más.
/// El celular es el de contacto, opcional (enmienda 30).
/// </summary>
public sealed record IniciarRegistroSolicitud(
    string? Dni, string? Nombres, string? Correo, string? Celular, string? Contrasena, AceptacionesSolicitud? Aceptaciones);

/// <summary>Cuerpo de <c>POST /registro/validar-datos</c> (esquema <c>ValidarDatosDeRegistro</c>, FR-049): los datos del primer paso.</summary>
public sealed record ValidarDatosDeRegistroSolicitud(string? Dni, string? Nombres, string? Correo, string? Celular);

/// <summary>
/// Cuerpo de <c>POST /registro/{registroId}/verificar</c> (esquema <c>VerificarRegistro</c>): solo el código del correo (enmienda 30).
/// Una propiedad no prevista, como el antiguo <c>codigoCelular</c>, responde <c>422 validacion</c> en lugar de ignorarse.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VerificarRegistroSolicitud(string? CodigoCorreo);

/// <summary>Cuerpo de <c>POST /registro/{registroId}/reenviar</c>.</summary>
public sealed record ReenviarCodigoSolicitud(string? Canal);

/// <summary>Respuesta de <c>GET /textos-legales</c> (esquema <c>TextoLegal</c>).</summary>
public sealed record TextoLegalRespuesta(Guid Id, string Tipo, int Version, string Titulo, string Contenido);

/// <summary>Respuesta de <c>POST /registro/{registroId}/reenviar</c> (esquema <c>EsperaReenvio</c>).</summary>
public sealed record EsperaReenvioRespuesta(int ReenviarEnSegundos);

/// <summary>Contadores de la casilla; en el módulo 1 siempre son cero (FR-016).</summary>
public sealed record ContadoresDeCasillaRespuesta(int Notificaciones, int Solicitudes, int Documentos);

/// <summary>Respuesta de <c>GET /casilla</c> (esquema <c>Casilla</c>): la bandeja vacía.</summary>
public sealed record CasillaRespuesta(string Estado, DateTimeOffset ActivadaEn, ContadoresDeCasillaRespuesta Contadores, IReadOnlyList<object> Elementos);
