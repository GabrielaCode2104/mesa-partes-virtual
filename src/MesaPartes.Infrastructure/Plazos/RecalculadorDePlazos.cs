using MesaPartes.Application.Plazos;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MesaPartes.Infrastructure.Plazos;

/// <summary>
/// Recorre todas las instituciones y recalcula sus plazos guardados con la regla vigente (T361, FR-276, R-223). Cada institución
/// se procesa en su propio ámbito con su contexto fijado, así el filtro global y RLS limitan cada recálculo a sus expedientes y
/// la auditoría queda en la institución del expediente. Es idempotente: si nada cambió, no escribe nada.
/// </summary>
public sealed partial class RecalculadorDePlazos(IServiceScopeFactory ambitos, ILogger<RecalculadorDePlazos> registro)
{
    public async Task EjecutarAsync(CancellationToken cancelacion)
    {
        List<Guid> instituciones;
        await using (var ambito = ambitos.CreateAsyncScope())
        {
            ambito.ServiceProvider.GetRequiredService<IFijadorDeContexto>().FijarPlataforma();
            var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
            instituciones = await db.Set<Institucion>().AsNoTracking().Select(i => i.Id).ToListAsync(cancelacion);
        }

        foreach (var institucion in instituciones)
        {
            await using var ambito = ambitos.CreateAsyncScope();
            ambito.ServiceProvider.GetRequiredService<IFijadorDeContexto>().FijarInstitucion(institucion);
            var cambiados = await ambito.ServiceProvider.GetRequiredService<RecalculoDePlazos>().RecalcularAsync(cancelacion);
            if (cambiados > 0)
            {
                Recalculados(registro, cambiados, institucion);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Se recalcularon {Cantidad} plazos de la institución {InstitucionId}.")]
    private static partial void Recalculados(ILogger registro, int cantidad, Guid institucionId);
}

/// <summary>
/// Corre <see cref="RecalculadorDePlazos"/> una vez al arrancar la API, en segundo plano para no retrasar el arranque (FR-276).
/// Un error se registra y no detiene la API: el recálculo vuelve a intentarse en el siguiente arranque.
/// </summary>
public sealed partial class RecalculoDePlazosAlArrancar(RecalculadorDePlazos recalculador, ILogger<RecalculoDePlazosAlArrancar> registro) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await recalculador.EjecutarAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // La API se detiene antes de terminar; se reintenta en el siguiente arranque.
        }
#pragma warning disable CA1031 // Un fallo del recálculo no debe detener la API.
        catch (Exception error)
#pragma warning restore CA1031
        {
            Fallo(registro, error);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "No se pudieron recalcular los plazos guardados al arrancar.")]
    private static partial void Fallo(ILogger registro, Exception error);
}

/// <summary>Expedientes con plazo en curso de la institución del contexto (T361); el filtro global limita la consulta.</summary>
public sealed class RepositorioDeRecalculoDePlazos(MesaPartesDbContext db) : IRepositorioDeRecalculoDePlazos
{
    private static readonly string[] EstadosConPlazoEnCurso =
        [EstadoDeExpediente.EnRevision, EstadoDeExpediente.Derivado, EstadoDeExpediente.EnAtencion, EstadoDeExpediente.ParaAprobacion];

    public async Task<IReadOnlyList<Expediente>> ExpedientesConPlazoEnCursoAsync(CancellationToken cancelacion)
        => await db.Set<Expediente>()
            .Where(e => EstadosConPlazoEnCurso.Contains(e.Estado) && e.InicioPlazoEn != null && e.VenceEn != null)
            .ToListAsync(cancelacion);

    public Task GuardarCambiosAsync(CancellationToken cancelacion) => db.SaveChangesAsync(cancelacion);
}

/// <summary>Registro del recálculo de plazos (T361).</summary>
public static class InfraestructuraDePlazos
{
    /// <summary>Registra el recálculo; el servicio de arranque se omite en <c>Testing</c>, donde las pruebas lo ejecutan a mano.</summary>
    public static IServiceCollection AgregarRecalculoDePlazos(this IServiceCollection servicios, string entorno)
    {
        servicios.AddScoped<IRepositorioDeRecalculoDePlazos, RepositorioDeRecalculoDePlazos>();
        servicios.AddScoped<RecalculoDePlazos>();
        servicios.AddSingleton<RecalculadorDePlazos>();
        if (!string.Equals(entorno, "Testing", StringComparison.Ordinal))
        {
            servicios.AddHostedService<RecalculoDePlazosAlArrancar>();
        }

        return servicios;
    }
}
