using System.Reflection;
using MesaPartes.Api.Controladores;
using MesaPartes.Api.Middleware;
using Microsoft.AspNetCore.Http;

namespace MesaPartes.Api.IntegrationTests.Pagos;

/// <summary>
/// T273 (FR-219): el webhook de Mercado Pago lo llama el proveedor, no un navegador, así que queda exento de la protección CSRF
/// mediante <see cref="ExentoDeCsrfAttribute"/>; todo lo demás sigue exigiendo <c>X-Requested-With: mpv</c>. Solo el webhook
/// lleva el atributo.
/// </summary>
public sealed class ExencionDeCsrfTests
{
    private static async Task<(int Estado, bool Siguio)> EjecutarAsync(Endpoint? endpoint)
    {
        var siguio = false;
        var middleware = new ProteccionCsrfMiddleware(_ =>
        {
            siguio = true;
            return Task.CompletedTask;
        });
        var contexto = new DefaultHttpContext();
        contexto.Request.Method = "POST";
        contexto.Response.Body = new MemoryStream();
        contexto.SetEndpoint(endpoint);

        await middleware.InvokeAsync(contexto);
        return (contexto.Response.StatusCode, siguio);
    }

    [Fact]
    public async Task Un_endpoint_exento_acepta_un_POST_sin_el_encabezado()
    {
        var endpoint = new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(new ExentoDeCsrfAttribute()), "webhook");

        var (_, siguio) = await EjecutarAsync(endpoint);

        Assert.True(siguio);
    }

    [Fact]
    public async Task Un_endpoint_sin_el_atributo_sigue_rechazando_el_POST_sin_el_encabezado()
    {
        var endpoint = new Endpoint(_ => Task.CompletedTask, EndpointMetadataCollection.Empty, "otro");

        var (estado, siguio) = await EjecutarAsync(endpoint);

        Assert.False(siguio);
        Assert.Equal(StatusCodes.Status403Forbidden, estado);
    }

    [Fact]
    public void Solo_el_webhook_de_Mercado_Pago_esta_exento()
    {
        var exentos = typeof(WebhookMercadoPagoController).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Cast<MemberInfo>().Append(t))
            .Where(m => m.GetCustomAttribute<ExentoDeCsrfAttribute>() is not null)
            .Select(m => m is Type t ? t.Name : $"{m.DeclaringType!.Name}.{m.Name}")
            .ToList();

        Assert.Equal([$"{nameof(WebhookMercadoPagoController)}.{nameof(WebhookMercadoPagoController.RecibirAsync)}"], exentos);
    }
}
