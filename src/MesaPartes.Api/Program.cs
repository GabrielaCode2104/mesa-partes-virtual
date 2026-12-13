using Hangfire;
using MesaPartes.Api;
using MesaPartes.Api.Configuracion;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.TareasEnSegundoPlano;

var builder = WebApplication.CreateBuilder(args);

// Modo de un solo uso (T047, P039): genera la semilla de plataforma envuelta con la KEK de Key Vault y la imprime. Va antes de
// registrar los servicios porque en Production la aplicación exige esa misma semilla para arrancar, y no necesita base de datos.
if (args.Contains(GeneradorDeSemillaDePlataforma.Argumento))
{
    return GeneradorDeSemillaDePlataforma.Ejecutar(
        builder.Configuration, builder.Environment.IsDevelopment(), Console.Out, Console.Error);
}

// Modo de un solo uso (T142): lo ejecuta el recurso migrador del AppHost. Con la cadena del superusuario de Aspire aplica
// roles.sql, asigna las contraseñas de los roles y migra con mpv_migrador; la API en sí nunca usa esa cadena.
if (args.Contains(PreparadorDeBaseDeDatos.Argumento))
{
    return await PreparadorDeBaseDeDatos.EjecutarAsync(builder.Configuration, Console.Out, Console.Error, CancellationToken.None);
}

// Modo de un solo uso (T452, enmienda 24): aplica las migraciones en producción con mpv_migrador desde el equipo de la persona
// responsable, antes de desplegar. La API no migra al arrancar; este modo no necesita claves, secretos ni las demás cadenas.
if (args.Contains(MigradorDeProduccion.Argumento))
{
    return await MigradorDeProduccion.EjecutarAsync(builder.Configuration, Console.Out, Console.Error, CancellationToken.None);
}

builder.UsarPuertoDelHospedaje(); // T451: el puerto que indica Render en PORT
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
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        BarridoDeMensajesJob.Registrar(app.Services.GetRequiredService<IRecurringJobManager>());
        LimpiezaDeRegistrosJob.Registrar(app.Services.GetRequiredService<IRecurringJobManager>());
    });
}

app.Run();
return 0;

// Permite que las pruebas de integración referencien el punto de entrada.
public partial class Program;
