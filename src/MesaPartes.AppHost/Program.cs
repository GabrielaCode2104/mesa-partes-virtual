var builder = DistributedApplication.CreateBuilder(args);

// PostgreSQL: la contraseña la genera Aspire como parámetro secreto ("postgres-password")
// y queda en los User Secrets del AppHost; nunca se escribe en el código.
// Versión mayor 18, la misma de Neon (producción) y de las pruebas (Testcontainers), con la imagen
// Debian para que la intercalación y el ordenamiento de texto coincidan entre los tres entornos.
var postgres = builder.AddPostgres("postgres")
    .WithImageTag("18")
    .WithDataVolume("mesapartes-postgres-datos");
var baseDeDatos = postgres.AddDatabase("mesapartes");

// Redis: caché distribuida (R-10). Sin contraseña en el código.
var redis = builder.AddRedis("redis");

// T142: en desarrollo la API usa siempre este PostgreSQL y este Redis, con los roles de la aplicación y nunca como
// superusuario (que se saltaría RLS). La contraseña de cada rol es un parámetro secreto que la persona responsable define en
// los User Secrets de este proyecto (Parameters:<nombre>); el AppHost no genera ni guarda ninguna.
var contrasenaMigrador = builder.AddParameter("mpv-migrador-password", secret: true);
var contrasenaAplicacion = builder.AddParameter("mpv-app-password", secret: true);
var contrasenaHangfire = builder.AddParameter("mpv-hangfire-password", secret: true);
var contrasenaCifrado = builder.AddParameter("mpv-cifrado-password", secret: true);

// Recurso de un solo uso: la misma API en su modo --preparar-base-de-datos. Recibe la cadena del superusuario de Aspire (solo
// él la recibe) y las contraseñas; aplica roles.sql, asigna las contraseñas y migra con mpv_migrador. Es idempotente.
var migrador = builder.AddProject<Projects.MesaPartes_Api>("migrador", opciones =>
    {
        opciones.ExcludeLaunchProfile = true;
        opciones.ExcludeKestrelEndpoints = true;
    })
    .WithArgs("--preparar-base-de-datos")
    .WithReference(baseDeDatos)
    .WithEnvironment("BaseDeDatos__ContrasenaMigrador", contrasenaMigrador)
    .WithEnvironment("BaseDeDatos__ContrasenaAplicacion", contrasenaAplicacion)
    .WithEnvironment("BaseDeDatos__ContrasenaHangfire", contrasenaHangfire)
    .WithEnvironment("BaseDeDatos__ContrasenaCifrado", contrasenaCifrado)
    .WaitFor(baseDeDatos);

// Cadena de conexión de un rol a este PostgreSQL (directa, como exige T039 para RLS y Hangfire).
ReferenceExpression CadenaDelRol(string rol, IResourceBuilder<ParameterResource> contrasena)
    => ReferenceExpression.Create(
        $"Host={postgres.Resource.Host};Port={postgres.Resource.Port};Database=mesapartes;Username={rol};Password={contrasena.Resource}");

// T144: secreto de origen compartido entre el Worker y la API. Es un parámetro secreto que la persona responsable define
// en los User Secrets de este proyecto (Parameters:mpv-secreto-origen, ver quickstart.md); nunca se escribe en un archivo
// versionado. El AppHost lo entrega a la API (Worker:SecretoOrigen) y al Worker (ORIGIN_SECRET).
var secretoDeOrigen = builder.AddParameter("mpv-secreto-origen", secret: true);

// La API no recibe la referencia a la base de datos de Aspire (la del superusuario): solo las cadenas de sus roles.
var api = builder.AddProject<Projects.MesaPartes_Api>("api")
    .WithReference(redis)
    .WithEnvironment("Worker__SecretoOrigen", secretoDeOrigen)
    // Subdominios locales de desarrollo: admin.mpv.localhost, losandes.mpv.localhost...
    .WithEnvironment("Plataforma__DominioBase", "mpv.localhost")
    .WithEnvironment("ConnectionStrings__Aplicacion", CadenaDelRol("mpv_app", contrasenaAplicacion))
    .WithEnvironment("ConnectionStrings__Cifrado", CadenaDelRol("mpv_cifrado", contrasenaCifrado))
    .WithEnvironment("ConnectionStrings__Hangfire", CadenaDelRol("mpv_hangfire", contrasenaHangfire))
    .WaitForCompletion(migrador)
    .WaitFor(redis)
    .WithHttpHealthCheck("/health");

// T144: Worker de Cloudflare en desarrollo (`wrangler dev` con wrangler.dev.toml, sin activos) delante de la API: inyecta
// X-Forwarded-Host y X-Origin-Secret como en producción. Wrangler toma BACKEND_URL y ORIGIN_SECRET del entorno del
// proceso (CLOUDFLARE_INCLUDE_PROCESS_ENV), así el secreto no pasa por argumentos ni por archivos. Escucha en el 8787.
var worker = builder.AddJavaScriptApp("worker", "../../web/worker", "dev:aspire")
    .WithHttpEndpoint(port: 8787, targetPort: 8787, name: "http", isProxied: false)
    .WithEnvironment("CLOUDFLARE_INCLUDE_PROCESS_ENV", "true")
    .WithEnvironment("WRANGLER_SEND_METRICS", "false")
    .WithEnvironment("BACKEND_URL", api.GetEndpoint("http"))
    .WithEnvironment("ORIGIN_SECRET", secretoDeOrigen)
    .WaitFor(api);

// Frontend de Vite (proyecto `web/`, T015): Aspire fija el puerto con PORT e inyecta la dirección del Worker en
// `services__worker__http__0`, que vite.config.ts usa para reenviar /api. La SPA nunca llama a la API directamente.
// El puerto externo es fijo (5173) para que las direcciones locales y los enlaces de invitación no cambien en cada arranque:
// http://admin.mpv.localhost:5173, http://losandes.mpv.localhost:5173... (Plataforma:Puerto = 5173).
builder.AddViteApp("web", "../../web")
    .WithEndpoint("http", endpoint => endpoint.Port = 5173)
    .WithReference(worker)
    .WaitFor(worker);

builder.Build().Run();
