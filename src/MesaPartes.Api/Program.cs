using Hangfire;
using MesaPartes.Api;
using MesaPartes.Api.Configuracion;
using MesaPartes.Infrastructure.TareasEnSegundoPlano;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AgregarServiciosDeLaAplicacion();

var app = builder.Build();

// Comando de configuración inicial (R-19): crea las invitaciones de los superadministradores y termina, sin levantar la API.
if (args.Contains(ArranqueDePlataforma.Argumento))
{
    var resultado = await ArranqueDePlataforma.EjecutarAsync(
        app.Services, app.Configuration["Plataforma:SuperadministradoresIniciales"], CancellationToken.None);
    Console.WriteLine(resultado.EsExito
        ? "Invitaciones de los superadministradores iniciales creadas y enviadas a sus correos."
        : $"No se creó nada: {resultado.Error!.Codigo}. {resultado.Error.Mensaje}");
    return resultado.EsExito ? 0 : 1;
}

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
return 0;

// Permite que las pruebas de integración referencien el punto de entrada.
public partial class Program;
