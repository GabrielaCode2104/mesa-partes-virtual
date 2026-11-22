# Licencias de los paquetes de terceros

Registro de los paquetes aprobados. La licencia se verificó leyendo el `.nuspec` de cada paquete en la caché local de NuGet (`~/.nuget/packages`).

## T025: paquetes base del backend (línea 10.x)

| Paquete | Versión | Licencia | Uso |
|---|---|---|---|
| Microsoft.EntityFrameworkCore | 10.0.15 | MIT | EF Core 10 (Infrastructure). |
| Npgsql.EntityFrameworkCore.PostgreSQL | 10.0.4 | PostgreSQL | Proveedor de EF Core para PostgreSQL (Infrastructure). |
| Microsoft.AspNetCore.Identity.EntityFrameworkCore | 10.0.15 | MIT | Almacén de ASP.NET Core Identity sobre EF Core (Infrastructure). |
| FluentValidation | 12.2.0 | Apache-2.0 | Validación de comandos (Application). |
| FluentValidation.DependencyInjectionExtensions | 12.2.0 | Apache-2.0 | Registro de validadores en el contenedor de dependencias (Application). |
| Microsoft.Extensions.Http.Resilience | 10.11.1 | MIT | Reintentos y cortacircuitos de clientes HTTP (Infrastructure). |
| Microsoft.Extensions.Caching.Hybrid | 10.11.1 | MIT | HybridCache: nivel local en memoria y nivel distribuido (Infrastructure). |
| Microsoft.Extensions.Caching.StackExchangeRedis | 10.0.15 | MIT | Respaldo Redis del nivel distribuido de HybridCache (Infrastructure). |
| StackExchange.Redis | 3.4.35 | MIT | Cliente de Redis, también para los contadores de límite de R-10 (Infrastructure). |

Nota: `Microsoft.Extensions.Caching.StackExchangeRedis` 10.0.15 exige `StackExchange.Redis` >= 2.7.27 (rango mínimo de NuGet). Se fija la 3.4.35, que cumple el rango; su compatibilidad en ejecución se comprueba en las pruebas de T056.
