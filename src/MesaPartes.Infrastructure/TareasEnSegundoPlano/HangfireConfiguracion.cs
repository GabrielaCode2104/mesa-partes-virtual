using Hangfire;
using Hangfire.PostgreSql;
using MesaPartes.Application.Puertos;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Infrastructure.TareasEnSegundoPlano;

/// <summary>Publica el trabajo de envío de un mensaje en Hangfire; los argumentos son solo identificadores (R-13).</summary>
public sealed class PublicadorDeEnvios(IBackgroundJobClient cliente) : IPublicadorDeEnvios
{
    public void Publicar(Guid mensajeId, Guid? institucionId)
        => cliente.Enqueue<EnvioDeMensajesJob>(trabajo => trabajo.EnviarAsync(mensajeId, institucionId, CancellationToken.None));
}

/// <summary>Registro de Hangfire con almacenamiento en PostgreSQL (T052, R-13).</summary>
public static class HangfireConfiguracion
{
    /// <summary>Esquema propio de Hangfire; pertenece al rol <c>mpv_hangfire</c> (roles.sql).</summary>
    public const string Esquema = "hangfire";

    /// <summary>
    /// Registra Hangfire con la cadena del rol <c>mpv_hangfire</c> (nunca la de la aplicación): ese rol solo ve su
    /// esquema. Debe ser una conexión directa a PostgreSQL, no al pooler de transacciones de Neon (T039). El servidor se
    /// inicia solo si <paramref name="iniciarServidor"/> es verdadero.
    /// </summary>
    public static IServiceCollection AgregarTareasEnSegundoPlano(
        this IServiceCollection servicios, string cadenaDeConexionHangfire, bool iniciarServidor)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentException.ThrowIfNullOrWhiteSpace(cadenaDeConexionHangfire);

        servicios.AddHangfire(configuracion => configuracion
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UsePostgreSqlStorage(
                opciones => opciones.UseNpgsqlConnection(cadenaDeConexionHangfire),
                new PostgreSqlStorageOptions { SchemaName = Esquema, PrepareSchemaIfNecessary = true }));

        if (iniciarServidor)
        {
            servicios.AddHangfireServer(opciones =>
            {
                opciones.WorkerCount = 2;
                opciones.SchedulePollingInterval = TimeSpan.FromSeconds(1);
            });
        }

        return servicios;
    }
}
