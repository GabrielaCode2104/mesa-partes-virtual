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

## T045, T050, T056 y T078: paquetes aprobados de antemano (versión estable más reciente compatible con .NET 10)

La licencia se verificó leyendo el `.nuspec` (y, cuando es un archivo, su `LICENSE.md`) en la caché local de NuGet. El `restore` no produce advertencias NU*.

| Paquete | Versión | Licencia | Uso |
|---|---|---|---|
| Hangfire.Core | 1.8.25 | LGPL-3.0 (opción multilicencia elegida; `LICENSE.md` del paquete) | Trabajos en segundo plano (T050, Infrastructure). |
| Hangfire.AspNetCore | 1.8.25 | LGPL-3.0 (`LICENSE.md` del paquete) | Integración de Hangfire con ASP.NET Core (T050, Infrastructure). |
| Hangfire.PostgreSql | 1.21.1 | LGPL-3.0 (`LICENSE.md` del paquete) | Almacenamiento de Hangfire en PostgreSQL (T050, Infrastructure). |
| Azure.Identity | 1.21.0 | MIT | Autenticación de Azure con identidad administrada (T045, Infrastructure). |
| Azure.Security.KeyVault.Keys | 4.10.2 | MIT | Envolver y desenvolver claves con la KEK de Key Vault (T045, Infrastructure). |
| Azure.Extensions.AspNetCore.Configuration.Secrets | 1.5.2 | MIT | Secretos de Key Vault como configuración (T045, Api). |
| AWSSDK.S3 | 4.1.2 | Apache-2.0 | Cliente S3 para Cloudflare R2 (T078, Infrastructure). |
| Testcontainers.Redis | 4.17.0 | MIT | Contenedor de Redis en las pruebas de integración (T056; misma versión que Testcontainers.PostgreSql). |
| Newtonsoft.Json | 13.0.4 | MIT | Solo fijación de versión transitiva: Hangfire.Core pide `>= 11.0.1`, que tiene la vulnerabilidad GHSA-5crp-9r3c-p9vr (NU1903); no se usa directamente. |

**Decisión de T078 (P024): sin paquetes para imágenes.** No se aceptan logotipos SVG. Los logotipos son PNG, JPEG o WebP, identificados por su firma de bytes, y sus dimensiones se leen del encabezado con código propio; por eso no se instala ninguna biblioteca de imágenes (se evitan las de licencia comercial) ni de saneamiento de SVG.

Hangfire se usa bajo LGPL-3.0 como biblioteca sin modificar (enlace dinámico por NuGet); no se adquiere ni se usa la edición comercial.

## T059: lista de contraseñas comunes

| Dato | Valor |
|---|---|
| Archivo | `src/MesaPartes.Application/Recursos/contrasenas-comunes.txt` |
| Fuente | SecLists (Daniel Miessler), <https://github.com/danielmiessler/SecLists>, carpeta `Passwords/Common-Credentials`: `xato-net-10-million-passwords-1000000.txt` y `Pwdb_top-1000000.txt` (última modificación en origen: 2025-05-08, confirmación `4ff3ff8`). |
| Licencia | MIT (© 2018 Daniel Miessler; texto en el `LICENSE` del repositorio de origen). |
| Entradas | 72 535, una por línea. |
| Preparación | Se unieron las dos listas de un millón de entradas, se pasaron a minúsculas, se conservaron solo las de 12 a 128 caracteres (la política de R-06 ya rechaza las más cortas), se quitaron duplicados y se ordenaron. La comparación de contraseñas debe hacerse también en minúsculas. |
| Descarga | Una sola vez, a mano; el CI no la descarga. |
