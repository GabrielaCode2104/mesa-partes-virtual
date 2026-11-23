using Hangfire;
using MesaPartes.Api.Configuracion;
using MesaPartes.Infrastructure.TareasEnSegundoPlano;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AgregarServiciosDeLaAplicacion();

var app = builder.Build();
app.UsarCanalizacionDeLaAplicacion();
app.MapDefaultEndpoints();
app.MapControllers();

// El barrido de mensajes pendientes (P025) se registra cuando hay servidor de trabajos.
if (!string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Hangfire")))
{
    app.Lifetime.ApplicationStarted.Register(
        () => BarridoDeMensajesJob.Registrar(app.Services.GetRequiredService<IRecurringJobManager>()));
}

app.Run();

// Permite que las pruebas de integración referencien el punto de entrada.
public partial class Program;
