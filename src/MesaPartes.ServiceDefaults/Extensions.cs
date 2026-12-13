using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MesaPartes.ServiceDefaults;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Microsoft.Extensions.Hosting;

/// <summary>
/// Configuración compartida de todos los servicios de la solución (T010):
/// OpenTelemetry básico, comprobaciones de salud, descubrimiento de servicios
/// y resiliencia por defecto en los clientes HTTP (R-14).
/// T068 agrega el atributo de institución por identificador y el filtro que impide registrar cuerpos de solicitudes
/// (<see cref="MesaPartes.ServiceDefaults.AtributosDeObservabilidad"/>); la redacción de cookies y encabezados de
/// autorización llega con T066.
/// </summary>
public static class Extensions
{
    private const string RutaDeSalud = "/health";
    private const string RutaDeVida = "/alive";

    public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.ConfigureOpenTelemetry();
        builder.AddDefaultHealthChecks();

        builder.Services.AddServiceDiscovery();

        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            // Resiliencia por defecto: reintentos, cortacircuitos y tiempos de espera.
            http.AddStandardResilienceHandler();
            http.AddServiceDiscovery();
        });

        return builder;
    }

    public static TBuilder ConfigureOpenTelemetry<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
            // T066: red de seguridad que redacta datos personales y credenciales antes de exportar.
            logging.AddProcessor(new ProcesadorDeRedaccionDeRegistros());
        });

        builder.Services.AddOpenTelemetry()
            .WithMetrics(metrics =>
            {
                metrics.AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation();
            })
            .WithTracing(tracing =>
            {
                tracing.AddSource(builder.Environment.ApplicationName)
                    .AddAspNetCoreInstrumentation(opciones =>
                        // Las rutas de salud no generan trazas.
                        opciones.Filter = contexto =>
                            !contexto.Request.Path.StartsWithSegments(RutaDeSalud)
                            && !contexto.Request.Path.StartsWithSegments(RutaDeVida))
                    .AddHttpClientInstrumentation()
                    // T068: ninguna traza lleva cuerpos de solicitudes ni de respuestas (RNF-12).
                    .AddProcessor(new ProcesadorSinCuerposDeSolicitud())
                    .AddProcessor(new ProcesadorDeRedaccionDeTrazas());
            });

        builder.AddOpenTelemetryExporters();

        return builder;
    }

    private static TBuilder AddOpenTelemetryExporters<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        // Aspire inyecta OTEL_EXPORTER_OTLP_ENDPOINT; sin él no se exporta nada.
        var usarExportador = !string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);
        if (usarExportador)
        {
            builder.Services.AddOpenTelemetry().UseOtlpExporter();
        }

        return builder;
    }

    public static TBuilder AddDefaultHealthChecks<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddHealthChecks()
            // Comprobación de que la aplicación responde.
            .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"]);

        return builder;
    }

    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        // T451 (enmienda 24, R-227): /alive responde en todos los entornos porque Render la usa como comprobación de salud.
        // Solo evalúa las comprobaciones con la etiqueta "live" (la del propio proceso): no consulta la base ni Redis y su
        // respuesta no lleva datos. /health, que evaluaría todas, sigue solo en desarrollo.
        app.MapHealthChecks(RutaDeVida, new HealthCheckOptions
        {
            Predicate = registro => registro.Tags.Contains("live")
        });

        if (app.Environment.IsDevelopment())
        {
            app.MapHealthChecks(RutaDeSalud);
        }

        return app;
    }
}
