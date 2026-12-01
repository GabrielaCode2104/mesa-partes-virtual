using MesaPartes.Application.Mensajeria;

namespace MesaPartes.Application.Puertos;

/// <summary>
/// Bandeja de salida de correo y SMS (patrón outbox, R-08, FR-035). <see cref="Encolar"/> agrega el mensaje a la unidad
/// de trabajo de la solicitud: se confirma o se descarta junto con el cambio de negocio, en la misma transacción. Después
/// de confirmar se llama a <see cref="PublicarPendientesAsync"/>, que encola en el segundo plano un trabajo por mensaje cuyos
/// argumentos son solo identificadores (nunca el destinatario ni los parámetros).
/// </summary>
public interface IBandejaDeSalida
{
    /// <summary>Agrega el mensaje a la unidad de trabajo y devuelve su identificador. No envía ni publica nada.</summary>
    /// <param name="plantilla">Nombre de una plantilla conocida; sus parámetros obligatorios deben estar presentes.</param>
    Guid Encolar(CanalDeMensaje canal, string plantilla, string destinatario, IReadOnlyDictionary<string, string> parametros);

    /// <summary>
    /// Publica los trabajos de envío de los mensajes encolados y los marca como publicados; llamar solo después de guardar
    /// el cambio. Si el proceso muere antes, el barrido recurrente (P025) los vuelve a publicar.
    /// </summary>
    Task PublicarPendientesAsync(CancellationToken cancelacion = default);
}

/// <summary>Publica el trabajo de segundo plano que envía un mensaje; los argumentos son solo identificadores (R-13).</summary>
public interface IPublicadorDeEnvios
{
    void Publicar(Guid mensajeId, Guid? institucionId);
}

/// <summary>
/// Fija el contexto de institución de una unidad de trabajo que no nace de una solicitud HTTP, como un trabajo de
/// segundo plano (R-02, R-13): debe hacerse antes de abrir la conexión a la base de datos.
/// </summary>
public interface IFijadorDeContexto
{
    void FijarInstitucion(Guid institucionId);

    void FijarPlataforma();
}
