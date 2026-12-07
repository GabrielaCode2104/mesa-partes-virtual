using System.Text.Json;
using Hangfire;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Notificaciones;
using MesaPartes.Infrastructure.Mensajeria;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MesaPartes.Infrastructure.TareasEnSegundoPlano;

/// <summary>
/// Trabajo de Hangfire que envía un mensaje de la bandeja de salida (T052, R-08, R-13, FR-035). Sus argumentos son solo
/// identificadores: el trabajo fija el contexto de institución <b>antes</b> de abrir la conexión (R-02), lee el mensaje
/// (que el contexto de EF Core descifra) y lo envía. Es idempotente: un mensaje ya enviado o fallido no se vuelve a
/// enviar. Si el envío falla lanza una excepción para que Hangfire reintente con retroceso exponencial; al agotar los
/// intentos deja el mensaje en estado fallido y termina sin excepción.
/// </summary>
public sealed partial class EnvioDeMensajesJob(
    MesaPartesDbContext db,
    IFijadorDeContexto fijador,
    IReloj reloj,
    IEnviadorDeCorreo correo,
    IEnviadorDeSms sms,
    ILogger<EnvioDeMensajesJob> registro)
{
    /// <summary>Intentos totales de envío, el primero incluido.</summary>
    public const int MaximoDeIntentos = 5;

    private const string EntidadNotificacion = "notificacion";

    /// <summary>Segundos de espera antes de cada reintento: crece al cuádruple.</summary>
    public static IReadOnlyList<int> RetrasosEnSegundos { get; } = [30, 120, 480, 1920];

    // Hangfire reintenta con los retrasos de arriba; los atributos exigen constantes, por eso se repiten aquí.
    [AutomaticRetry(Attempts = MaximoDeIntentos - 1, DelaysInSeconds = [30, 120, 480, 1920], OnAttemptsExceeded = AttemptsExceededAction.Fail)]
    public async Task EnviarAsync(Guid mensajeId, Guid? institucionId, CancellationToken cancelacion = default)
    {
        if (institucionId is { } institucion)
        {
            fijador.FijarInstitucion(institucion);
        }
        else
        {
            fijador.FijarPlataforma();
        }

        // El mensaje se toma con un bloqueo de fila: si otro trabajo (por ejemplo, el publicado de nuevo por el barrido) ya lo
        // está enviando, este se salta (SKIP LOCKED) y nunca se envía dos veces a la vez. Si el otro ya terminó, el estado
        // deja de ser «pendiente» y tampoco se envía.
        await using var transaccion = await db.Database.BeginTransactionAsync(cancelacion);
        var mensaje = await db.Set<MensajeSaliente>()
            .FromSqlInterpolated(
                $"SELECT * FROM mensajes_salientes WHERE id = {mensajeId} AND estado = 'pendiente' FOR UPDATE SKIP LOCKED")
            .SingleOrDefaultAsync(cancelacion);
        if (mensaje is null)
        {
            return; // idempotente: ya enviado, fallido, tomado por otro trabajo o inexistente para esta institución
        }

        mensaje.Intentos++;
        try
        {
            await EnviarPorSuCanalAsync(mensaje, cancelacion);
            mensaje.Estado = MensajeSaliente.EstadoEnviado;
            mensaje.EnviadoEn = reloj.AhoraUtc;
            BorrarParametros(mensaje);
            await db.SaveChangesAsync(cancelacion);
            await transaccion.CommitAsync(cancelacion);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Solo el tipo de la excepción: el mensaje del proveedor podría incluir el destinatario y Hangfire lo guarda.
            AvisarFallo(mensajeId, mensaje.Intentos, ex.GetType().Name);

            if (mensaje.Intentos >= MaximoDeIntentos)
            {
                mensaje.Estado = MensajeSaliente.EstadoFallido;
                BorrarParametros(mensaje);
                await AuditarAvisoFallidoAsync(mensaje);
                await db.SaveChangesAsync(CancellationToken.None);
                await transaccion.CommitAsync(CancellationToken.None);
                return;
            }

            await db.SaveChangesAsync(CancellationToken.None);
            await transaccion.CommitAsync(CancellationToken.None);
            throw new InvalidOperationException(
                $"Falló el envío del mensaje {mensajeId} (intento {mensaje.Intentos}, {ex.GetType().Name}).");
        }
    }

    /// <summary>
    /// Si el mensaje que agotó sus intentos es el aviso de una notificación de la casilla, lo registra en la auditoría como
    /// <c>notificacion.aviso_fallido</c> sobre la notificación, en la misma transacción que deja el mensaje fallido (enmienda 23,
    /// FR-249, FR-306). Lo registra el sistema, sin actor, y el motivo es solo el canal: nunca el destinatario. El evento se agrega
    /// con los mismos campos que <c>RegistroDeAuditoria</c>, sin la huella de origen porque no hay solicitud.
    /// </summary>
    private async Task AuditarAvisoFallidoAsync(MensajeSaliente mensaje)
    {
        var notificacionId = await db.Set<NotificacionDeCasilla>().AsNoTracking()
            .Where(n => n.MensajeCorreoId == mensaje.Id || n.MensajeSmsId == mensaje.Id)
            .Select(n => (Guid?)n.Id)
            .FirstOrDefaultAsync(CancellationToken.None);
        if (notificacionId is null)
        {
            return;
        }

        db.Add(new EventoDeAuditoria
        {
            InstitucionId = mensaje.InstitucionId,
            OcurrioEn = reloj.AhoraUtc,
            Accion = CatalogoDeAcciones.NotificacionAvisoFallido,
            EntidadTipo = EntidadNotificacion,
            EntidadId = notificacionId,
            Resultado = ResultadoDeAuditoria.Fallo,
            Motivo = mensaje.Canal,
        });
    }

    /// <summary>
    /// Borra los parámetros del mensaje (el código de verificación o el enlace con el token de una invitación) en cuanto ya no se van a
    /// usar: al enviarse o al agotar los intentos. Hasta entonces quedan cifrados en la cola. Se anulan las dos columnas porque el
    /// interceptor de cifrado conserva el sobre cuando el texto en claro es nulo (R-08, R-21, FR-035).
    /// </summary>
    private static void BorrarParametros(MensajeSaliente mensaje)
    {
        mensaje.ParametrosEnClaro = null;
        mensaje.Parametros = null;
    }

    private async Task EnviarPorSuCanalAsync(MensajeSaliente mensaje, CancellationToken cancelacion)
    {
        var parametros = JsonSerializer.Deserialize<Dictionary<string, string>>(
                mensaje.ParametrosEnClaro ?? throw new InvalidOperationException("El mensaje no tiene parámetros."))
            ?? throw new InvalidOperationException("Los parámetros del mensaje no son válidos.");
        var destinatario = mensaje.DestinatarioEnClaro ?? throw new InvalidOperationException("El mensaje no tiene destinatario.");

        if (mensaje.Canal == MensajeSaliente.CanalCorreo)
        {
            var texto = PlantillasDeMensajes.Renderizar(mensaje.Plantilla, CanalDeMensaje.Correo, parametros);
            await correo.EnviarAsync(new MensajeDeCorreo(destinatario, texto.Asunto, texto.Texto), cancelacion);
        }
        else
        {
            var texto = PlantillasDeMensajes.Renderizar(mensaje.Plantilla, CanalDeMensaje.Sms, parametros);
            await sms.EnviarAsync(new MensajeDeSms(destinatario, texto.Texto), cancelacion);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Falló el envío del mensaje {MensajeId} (intento {Intento}): {TipoDeError}.")]
    private partial void AvisarFallo(Guid mensajeId, int intento, string tipoDeError);
}
