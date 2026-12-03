using System.Reflection;

namespace MesaPartes.Architecture.Tests;

/// <summary>
/// T260, regla de arquitectura 9 (FR-217, principio IV): solo <c>Infrastructure.Pagos</c> habla con la API de Mercado Pago, y
/// ningún caso de uso ni DTO de creación de un pago recibe monto, moneda ni trámite del cliente. La del controlador falla hasta
/// T273; la de la API de Mercado Pago cobra sentido con el cliente real (T270).
/// </summary>
public sealed class ReglasDePagosTests
{
    private const string Api = "api.mercadopago.com";

    [Fact]
    public void Solo_Infrastructure_Pagos_menciona_la_API_de_Mercado_Pago()
    {
        var fuera = CapasDeLaSolucion.ArchivosDeCodigoFuente()
            .Where(ruta => File.ReadAllText(ruta).Contains(Api, StringComparison.OrdinalIgnoreCase))
            .Where(ruta => !ruta.Replace('\\', '/').Contains("/src/MesaPartes.Infrastructure/Pagos/", StringComparison.Ordinal))
            .ToList();

        Assert.True(fuera.Count == 0, $"Archivos fuera de Infrastructure.Pagos que llaman a Mercado Pago: {string.Join(", ", fuera)}");
    }

    [Fact]
    public void Iniciar_un_pago_no_recibe_monto_moneda_ni_tramite()
    {
        var servicio = CapasDeLaSolucion.Cargar(CapasDeLaSolucion.Application).GetType("MesaPartes.Application.Pagos.IPagos", throwOnError: true)!;
        var iniciar = servicio.GetMethod("IniciarAsync")!;

        Assert.Equal(["solicitanteId", "expedienteId", "cancelacion"], iniciar.GetParameters().Select(p => p.Name));
    }

    [Fact]
    public void La_accion_iniciarPago_del_controlador_no_tiene_cuerpo_con_monto()
    {
        var controlador = CapasDeLaSolucion.Cargar(CapasDeLaSolucion.Api).GetType("MesaPartes.Api.Controladores.PagosController");
        Assert.NotNull(controlador);

        var parametros = controlador!.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .SelectMany(m => m.GetParameters())
            .Select(p => p.ParameterType)
            .Where(t => !t.IsPrimitive && t != typeof(string) && t != typeof(Guid) && t != typeof(CancellationToken))
            .SelectMany(t => t.GetProperties())
            .Select(p => p.Name.ToLowerInvariant());

        Assert.DoesNotContain(parametros, n => n.Contains("monto", StringComparison.Ordinal) || n.Contains("moneda", StringComparison.Ordinal)
            || n.Contains("amount", StringComparison.Ordinal) || n.Contains("tramite", StringComparison.Ordinal));
    }
}
