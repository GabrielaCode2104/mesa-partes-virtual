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

var api = builder.AddProject<Projects.MesaPartes_Api>("api")
    .WithReference(baseDeDatos)
    .WithReference(redis)
    .WaitFor(baseDeDatos)
    .WaitFor(redis)
    .WithHttpHealthCheck("/health");

// Frontend de Vite (proyecto `web/`, T015): Aspire fija el puerto con PORT e inyecta la dirección
// de la API en `services__api__http__0`, que vite.config.ts usa para reenviar /api.
builder.AddViteApp("web", "../../web")
    .WithReference(api)
    .WaitFor(api);

builder.Build().Run();
