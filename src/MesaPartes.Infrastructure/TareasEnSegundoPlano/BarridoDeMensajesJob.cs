using Hangfire;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MesaPartes.Infrastructure.TareasEnSegundoPlano;

/// <summary>
/// Barrido recurrente de la bandeja de salida (P025, R-13, FR-035). Las alertas de la casilla son requisito de validez de la
/// notificación (Ley 31736): si el proceso muere entre confirmar el mensaje y publicar su trabajo, el mensaje queda
/// <c>pendiente</c> sin <c>publicado_en</c>. Cada 5 minutos este trabajo recorre la plataforma y cada institución, con su
/// contexto fijado en un ámbito propio (R-02), y vuelve a publicar los pendientes sin trabajo con más de 10 minutos. Es
/// idempotente: marca <c>publicado_en</c> y el envío (<see cref="EnvioDeMensajesJob"/>) no repite un mensaje ya enviado ni
/// uno que otro trabajo está enviando. No lleva argumentos.
/// </summary>
public sealed partial class BarridoDeMensajesJob(
    IServiceScopeFactory ambitos, IReloj reloj, ILogger<BarridoDeMensajesJob> registro)
{
    /// <summary>Identificador del trabajo recurrente en Hangfire.</summary>
    public const string IdentificadorRecurrente = "barrido-de-mensajes";

    /// <summary>Cada 5 minutos.</summary>
    public const string Cron = "*/5 * * * *";

    /// <summary>Un pendiente sin trabajo solo se reprograma pasado este tiempo, para no competir con la publicación normal.</summary>
    public static readonly TimeSpan EdadMinima = TimeSpan.FromMinutes(10);

    /// <summary>Registra el trabajo recurrente (se llama al arrancar el servidor de trabajos).</summary>
    public static void Registrar(IRecurringJobManager administrador)
    {
        ArgumentNullException.ThrowIfNull(administrador);
        administrador.AddOrUpdate<BarridoDeMensajesJob>(
            IdentificadorRecurrente, trabajo => trabajo.ReprogramarPendientesAsync(CancellationToken.None), Cron);
    }

    /// <summary>Recorre la plataforma y todas las instituciones; devuelve cuántos mensajes volvió a publicar.</summary>
    public async Task<int> ReprogramarPendientesAsync(CancellationToken cancelacion = default)
    {
        var instituciones = await ListarInstitucionesAsync(cancelacion);
        var total = 0;

        // null = ámbito de plataforma (mensajes sin institución).
        foreach (var institucionId in instituciones.Select(id => (Guid?)id).Prepend(null))
        {
            try
            {
                total += await ReprogramarDeAsync(institucionId, cancelacion);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Una institución con problemas no detiene a las demás; el próximo barrido lo vuelve a intentar.
                AvisarFallo(institucionId, ex.GetType().Name);
            }
        }

        return total;
    }

    private async Task<List<Guid>> ListarInstitucionesAsync(CancellationToken cancelacion)
    {
        await using var ambito = ambitos.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<IFijadorDeContexto>().FijarPlataforma();
        return await ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>()
            .Set<Institucion>().Select(i => i.Id).ToListAsync(cancelacion);
    }

    private async Task<int> ReprogramarDeAsync(Guid? institucionId, CancellationToken cancelacion)
    {
        await using var ambito = ambitos.CreateAsyncScope();
        var servicios = ambito.ServiceProvider;
        var fijador = servicios.GetRequiredService<IFijadorDeContexto>();
        if (institucionId is { } id)
        {
            fijador.FijarInstitucion(id);
        }
        else
        {
            fijador.FijarPlataforma();
        }

        var db = servicios.GetRequiredService<MesaPartesDbContext>();
        var ahora = reloj.AhoraUtc;
        var limite = ahora - EdadMinima;
        var huerfanos = await db.Set<MensajeSaliente>()
            .Where(m => m.Estado == MensajeSaliente.EstadoPendiente && m.PublicadoEn == null && m.CreadoEn <= limite)
            .Select(m => m.Id)
            .ToListAsync(cancelacion);
        if (huerfanos.Count == 0)
        {
            return 0;
        }

        var publicador = servicios.GetRequiredService<IPublicadorDeEnvios>();
        foreach (var mensajeId in huerfanos)
        {
            publicador.Publicar(mensajeId, institucionId);
        }

        await db.Set<MensajeSaliente>()
            .Where(m => huerfanos.Contains(m.Id))
            .ExecuteUpdateAsync(m => m.SetProperty(x => x.PublicadoEn, ahora), cancelacion);
        AvisarReprogramados(huerfanos.Count, institucionId);
        return huerfanos.Count;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Se volvieron a publicar {Cantidad} mensajes pendientes sin trabajo (institución {InstitucionId}).")]
    private partial void AvisarReprogramados(int cantidad, Guid? institucionId);

    [LoggerMessage(Level = LogLevel.Error, Message = "El barrido de mensajes falló para la institución {InstitucionId}: {TipoDeError}.")]
    private partial void AvisarFallo(Guid? institucionId, string tipoDeError);
}
