using Hangfire;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Verificacion;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MesaPartes.Infrastructure.TareasEnSegundoPlano;

/// <summary>
/// Limpieza recurrente de los registros pendientes vencidos y de los códigos de verificación vencidos (T097, FR-007, FR-009). Un
/// registro pendiente guarda datos personales cifrados y expira a la hora: pasado ese tiempo no sirve para nada y se elimina (sus
/// códigos se eliminan con él). Los códigos vencidos que quedaron sueltos se eliminan pasado un día. Recorre cada institución con su
/// contexto fijado en un ámbito propio (R-02); es idempotente y no lleva argumentos.
/// </summary>
public sealed partial class LimpiezaDeRegistrosJob(IServiceScopeFactory ambitos, IReloj reloj, ILogger<LimpiezaDeRegistrosJob> registro)
{
    public const string IdentificadorRecurrente = "limpieza-de-registros";

    /// <summary>Cada hora, en el minuto 15.</summary>
    public const string Cron = "15 * * * *";

    /// <summary>Un código vencido se conserva un día antes de eliminarlo (constancia de intentos recientes).</summary>
    public static readonly TimeSpan RetencionDeCodigosVencidos = TimeSpan.FromDays(1);

    public static void Registrar(IRecurringJobManager administrador)
    {
        ArgumentNullException.ThrowIfNull(administrador);
        administrador.AddOrUpdate<LimpiezaDeRegistrosJob>(IdentificadorRecurrente, trabajo => trabajo.LimpiarAsync(CancellationToken.None), Cron);
    }

    /// <summary>Devuelve cuántos registros pendientes y códigos eliminó, en total.</summary>
    public async Task<int> LimpiarAsync(CancellationToken cancelacion = default)
    {
        List<Guid> instituciones;
        await using (var ambito = ambitos.CreateAsyncScope())
        {
            ambito.ServiceProvider.GetRequiredService<IFijadorDeContexto>().FijarPlataforma();
            instituciones = await ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>()
                .Set<Institucion>().Select(i => i.Id).ToListAsync(cancelacion);
        }

        var total = 0;
        foreach (var institucionId in instituciones)
        {
            try
            {
                total += await LimpiarDeAsync(institucionId, cancelacion);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AvisarFallo(institucionId, ex.GetType().Name);
            }
        }

        return total;
    }

    private async Task<int> LimpiarDeAsync(Guid institucionId, CancellationToken cancelacion)
    {
        await using var ambito = ambitos.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<IFijadorDeContexto>().FijarInstitucion(institucionId);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var ahora = reloj.AhoraUtc;

        var registros = await db.Set<RegistroPendiente>().Where(r => r.ExpiraEn <= ahora).ExecuteDeleteAsync(cancelacion);
        var limite = ahora - RetencionDeCodigosVencidos;
        var vencidos = await db.Set<CodigoVerificacion>().Where(c => c.ExpiraEn <= limite).ExecuteDeleteAsync(cancelacion);
        if (registros + vencidos > 0)
        {
            AvisarLimpieza(registros, vencidos, institucionId);
        }

        return registros + vencidos;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Limpieza de registros: {Registros} registros pendientes y {Codigos} códigos vencidos eliminados (institución {InstitucionId}).")]
    private partial void AvisarLimpieza(int registros, int codigos, Guid institucionId);

    [LoggerMessage(Level = LogLevel.Error, Message = "La limpieza de registros falló para la institución {InstitucionId}: {TipoDeError}.")]
    private partial void AvisarFallo(Guid institucionId, string tipoDeError);
}
