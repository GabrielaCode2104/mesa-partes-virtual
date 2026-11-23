using System.Text.Json;
using Hangfire;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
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

        var mensaje = await db.Set<MensajeSaliente>().SingleOrDefaultAsync(m => m.Id == mensajeId, cancelacion);
        if (mensaje is null || mensaje.Estado != MensajeSaliente.EstadoPendiente)
        {
            return; // idempotente: ya enviado, fallido o inexistente para esta institución
        }

        mensaje.Intentos++;
        try
        {
            await EnviarPorSuCanalAsync(mensaje, cancelacion);
            mensaje.Estado = MensajeSaliente.EstadoEnviado;
            mensaje.EnviadoEn = reloj.AhoraUtc;
            await db.SaveChangesAsync(cancelacion);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Solo el tipo de la excepción: el mensaje del proveedor podría incluir el destinatario y Hangfire lo guarda.
            AvisarFallo(mensajeId, mensaje.Intentos, ex.GetType().Name);

            if (mensaje.Intentos >= MaximoDeIntentos)
            {
                mensaje.Estado = MensajeSaliente.EstadoFallido;
                await db.SaveChangesAsync(CancellationToken.None);
                return;
            }

            await db.SaveChangesAsync(CancellationToken.None);
            throw new InvalidOperationException(
                $"Falló el envío del mensaje {mensajeId} (intento {mensaje.Intentos}, {ex.GetType().Name}).");
        }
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
