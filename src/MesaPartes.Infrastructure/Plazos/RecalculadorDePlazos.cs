using MesaPartes.Application.Plazos;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Configuraciones;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace MesaPartes.Infrastructure.Plazos;

/// <summary>
/// Recorre todas las instituciones y recalcula sus plazos guardados con la regla vigente (T361, FR-276, R-223). Cada institución
/// se procesa en su propio ámbito con su contexto fijado, así el filtro global y RLS limitan cada recálculo a sus expedientes y
/// la auditoría queda en la institución del expediente. Corre una sola vez por institución: después solo comprueba el registro en
/// <c>ejecuciones_unicas</c> (T386, R-226).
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
            try
            {
                var cambiados = await ambito.ServiceProvider.GetRequiredService<RecalculoDePlazos>().RecalcularAsync(cancelacion);
                if (cambiados > 0)
                {
                    Recalculados(registro, cambiados, institucion);
                }
            }
            catch (DbUpdateException error) when (error is DbUpdateConcurrencyException || error.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: EjecucionUnicaConfiguracion.ClavePrimaria,
            })
            {
                // T386 (R-226): otra instancia guardó primero. Su guardado ya llevó los vencimientos, la auditoría y el registro.
                // El de esta instancia se revirtió completo, ya sea al chocar con la clave primaria del registro o con la
                // versión de un expediente que la otra ya cambió.
                YaRecalculadaPorOtraInstancia(registro, institucion);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Se recalcularon {Cantidad} plazos de la institución {InstitucionId}.")]
    private static partial void Recalculados(ILogger registro, int cantidad, Guid institucionId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Otra instancia ya recalculó los plazos de la institución {InstitucionId}.")]
    private static partial void YaRecalculadaPorOtraInstancia(ILogger registro, Guid institucionId);
}

/// <summary>
/// Al arrancar la API, en segundo plano para no retrasar el arranque, comprueba con <see cref="RecalculadorDePlazos"/> qué
/// instituciones no tienen todavía el registro del recálculo y solo en esas recalcula (FR-276, R-226). Un error se registra y no
/// detiene la API: la institución sin registro se reintenta en el siguiente arranque.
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

    public Task<bool> YaEjecutadaAsync(string clave, CancellationToken cancelacion)
        => db.Set<EjecucionUnica>().AsNoTracking().AnyAsync(e => e.Clave == clave, cancelacion);

    public void Agregar(EjecucionUnica ejecucion) => db.Add(ejecucion);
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
