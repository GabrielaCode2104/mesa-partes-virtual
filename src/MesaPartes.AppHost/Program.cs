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

// La API no recibe la referencia a la base de datos de Aspire (la del superusuario): solo las cadenas de sus roles.
var api = builder.AddProject<Projects.MesaPartes_Api>("api")
    .WithReference(redis)
    .WithEnvironment("ConnectionStrings__Aplicacion", CadenaDelRol("mpv_app", contrasenaAplicacion))
    .WithEnvironment("ConnectionStrings__Cifrado", CadenaDelRol("mpv_cifrado", contrasenaCifrado))
    .WithEnvironment("ConnectionStrings__Hangfire", CadenaDelRol("mpv_hangfire", contrasenaHangfire))
    .WaitForCompletion(migrador)
    .WaitFor(redis)
    .WithHttpHealthCheck("/health");

// Frontend de Vite (proyecto `web/`, T015): Aspire fija el puerto con PORT e inyecta la dirección
// de la API en `services__api__http__0`, que vite.config.ts usa para reenviar /api.
builder.AddViteApp("web", "../../web")
    .WithReference(api)
    .WaitFor(api);

builder.Build().Run();
