var builder = DistributedApplication.CreateBuilder(args);

// PostgreSQL: la contraseña la genera Aspire como parámetro secreto ("postgres-password")
// y queda en los User Secrets del AppHost; nunca se escribe en el código.
var postgres = builder.AddPostgres("postgres")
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

// Frontend de Vite (el proyecto `web/` se crea en T015).
builder.AddViteApp("web", "../../web")
    .WithReference(api)
    .WaitFor(api);

builder.Build().Run();
