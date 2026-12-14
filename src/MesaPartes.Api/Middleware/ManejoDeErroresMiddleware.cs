using FluentValidation;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Puertos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MesaPartes.Api.Middleware;

/// <summary>
/// Errores comunes en formato RFC 9457 con el campo <c>codigo</c> (T066, RNF-12, R-20). Una excepción no controlada responde
/// 500 <c>error_interno</c> sin su mensaje, su traza ni datos de la solicitud: se registra solo el tipo de la excepción.
/// Un 404 o 405 sin cuerpo también se convierte en problema.
/// </summary>
public sealed partial class ManejoDeErroresMiddleware(RequestDelegate siguiente, ILogger<ManejoDeErroresMiddleware> registro)
{
    public async Task InvokeAsync(HttpContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        try
        {
            await siguiente(contexto);
        }
        catch (OperationCanceledException) when (contexto.RequestAborted.IsCancellationRequested)
        {
            // La persona cerró la conexión: no es un error del servidor.
            contexto.Response.StatusCode = 499;
            return;
        }
        catch (AlmacenamientoNoDisponibleException) when (!contexto.Response.HasStarted)
        {
            // El adaptador ya registró el estado, el código y el bucket; aquí no hay nada más que contar.
            contexto.Response.Clear();
            await RespuestaProblema.EscribirAsync(
                contexto.Response, StatusCodes.Status503ServiceUnavailable, "almacenamiento_no_disponible",
                "No pudimos guardar o leer el documento en este momento. Inténtelo de nuevo en unos minutos.");
            return;
        }
        catch (Exception ex)
        {
            AvisarError(ex.GetType().Name, contexto.Request.Method);
            if (contexto.Response.HasStarted)
            {
                throw;
            }

            contexto.Response.Clear();
            await RespuestaProblema.EscribirAsync(
                contexto.Response, StatusCodes.Status500InternalServerError, "error_interno", "Ocurrió un error inesperado.");
            return;
        }

        if (!contexto.Response.HasStarted && contexto.Response.ContentLength is null && string.IsNullOrEmpty(contexto.Response.ContentType))
        {
            var (codigo, titulo) = contexto.Response.StatusCode switch
            {
                StatusCodes.Status404NotFound => ("no_encontrado", "No se encontró lo solicitado."),
                StatusCodes.Status405MethodNotAllowed => ("accion_no_permitida", "Método no permitido."),
                _ => (null, null),
            };
            if (codigo is not null && titulo is not null)
            {
                await RespuestaProblema.EscribirAsync(contexto.Response, contexto.Response.StatusCode, codigo, titulo);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Excepción no controlada ({TipoDeError}) en una solicitud {Metodo}.")]
    private partial void AvisarError(string tipoDeError, string metodo);
}

/// <summary>
/// Ejecuta los validadores de FluentValidation de los argumentos de una acción (T066): si alguno falla responde 422 con
/// <c>codigo: validacion</c> y un error por campo (solo campo y código; nunca el valor enviado, que puede ser un dato personal).
/// </summary>
public sealed class FiltroDeValidacion(IServiceProvider servicios) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var errores = new List<Dictionary<string, string>>();
        foreach (var argumento in context.ActionArguments.Values.Where(a => a is not null))
        {
            var tipoDelValidador = typeof(IValidator<>).MakeGenericType(argumento!.GetType());
            if (servicios.GetService(tipoDelValidador) is not IValidator validador)
            {
                continue;
            }

            var resultado = await validador.ValidateAsync(
                new ValidationContext<object>(argumento), context.HttpContext.RequestAborted);
            errores.AddRange(resultado.Errors.Select(e => new Dictionary<string, string>
            {
                ["campo"] = e.PropertyName,
                ["codigo"] = e.ErrorCode,
            }));
        }

        if (errores.Count > 0)
        {
            context.Result = RespuestaDeValidacion.Crear(errores);
            return;
        }

        await next();
    }
}

/// <summary>Respuesta 422 <c>validacion</c> con los errores por campo.</summary>
public static class RespuestaDeValidacion
{
    public static ObjectResult Crear(IReadOnlyList<Dictionary<string, string>> errores)
    {
        var cuerpo = new Dictionary<string, object>
        {
            ["type"] = "about:blank",
            ["title"] = "Revise los datos ingresados.",
            ["status"] = StatusCodes.Status422UnprocessableEntity,
            ["codigo"] = "validacion",
            ["errores"] = errores,
        };
        var resultado = new ObjectResult(cuerpo) { StatusCode = StatusCodes.Status422UnprocessableEntity };
        resultado.ContentTypes.Add("application/problem+json");
        return resultado;
    }

    /// <summary>Convierte los errores del modelo (DataAnnotations y formato del cuerpo) sin incluir los valores enviados.</summary>
    public static IActionResult DesdeElModelo(ActionContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var errores = contexto.ModelState
            .Where(e => e.Value is { Errors.Count: > 0 })
            .Select(e => new Dictionary<string, string>
            {
                ["campo"] = e.Key.TrimStart('$', '.'),
                ["codigo"] = "valor_invalido",
            })
            .ToList();
        return Crear(errores);
    }
}
