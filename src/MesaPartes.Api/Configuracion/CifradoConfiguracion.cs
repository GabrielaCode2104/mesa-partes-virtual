using System.Text.Json.Serialization;
using FluentValidation;
using MesaPartes.Api.Middleware;
using MesaPartes.Application.Compartido;
using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure;

namespace MesaPartes.Api.Configuracion;

/// <summary>
/// Composición de la API (T066): une lo propio de las solicitudes HTTP (contexto de institución, autenticación, limitación,
/// validación y controladores) con la composición de Infrastructure (<see cref="InfraestructuraConfiguracion"/>). La API no
/// toca EF Core ni Npgsql: eso vive en Infrastructure.
/// </summary>
public static class CifradoConfiguracion
{
    public static WebApplicationBuilder AgregarServiciosDeLaAplicacion(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var configuracion = builder.Configuration;
        var servicios = builder.Services;

        if (string.IsNullOrWhiteSpace(configuracion["Worker:SecretoOrigen"]))
        {
            throw new InvalidOperationException("Falta la configuración Worker:SecretoOrigen; la API no puede arrancar sin ella.");
        }

        // T358 (RNF-28): MVC nunca registra por debajo de Information, sin importar la configuración.
        builder.Logging.FijarNivelMinimoDeMvc();

        var limites = configuracion.GetSection("Limites").Get<LimitesOptions>() ?? new LimitesOptions();

        // Contexto de institución con ámbito de solicitud (T032) y su forma para trabajos en segundo plano.
        servicios.AgregarResolucionDeInstitucion(configuracion);
        servicios.AddScoped<IFijadorDeContexto>(p => p.GetRequiredService<ContextoDeInstitucion>());
        servicios.AgregarInfraestructura(configuracion, builder.Environment.IsDevelopment(), builder.Environment.EnvironmentName);

        servicios.AgregarAutenticacionPorSesion();
        servicios.AgregarAutorizacionDelModuloDos();
        servicios.AgregarLimitacion(limites);
        servicios.AddValidatorsFromAssemblyContaining<SeguridadOptions>();
        // Enmienda 18 (T396): los contratos no declaran campos anulables, así que un dato ausente no se escribe en `null`.
        servicios.AddControllers(opciones => opciones.Filters.Add<FiltroDeValidacion>())
            .AddJsonOptions(opciones => opciones.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)
            .ConfigureApiBehaviorOptions(opciones => opciones.InvalidModelStateResponseFactory = RespuestaDeValidacion.DesdeElModelo);
        return builder;
    }

    /// <summary>Canalización de la API en el orden de R-02: errores, institución, autenticación, CSRF, límites y autorización.</summary>
    public static WebApplication UsarCanalizacionDeLaAplicacion(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseMiddleware<ManejoDeErroresMiddleware>();
        app.UsarResolucionDeInstitucion();
        app.UseAuthentication();
        app.UsarProteccionCsrf();
        app.UseRateLimiter();
        app.UseAuthorization();
        return app;
    }
}
