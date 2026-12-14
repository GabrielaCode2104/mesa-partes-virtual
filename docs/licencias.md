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

## T494: unión de PDF (enmienda 32, research R-234)

Aprobados e instalados por la persona responsable. La licencia de PDFsharp se verificó en el `.nuspec` del paquete en la caché local de NuGet (expresión `MIT`); la 6.5.0 figura como AGPL y no se usa.

| Paquete | Versión | Licencia | Uso |
|---|---|---|---|
| PDFsharp | 6.2.4 | MIT | Unir el PDF original con la hoja de firma del entregable (T496). Solo en Infrastructure. |
| System.Security.Cryptography.Pkcs | 8.0.2 | MIT | Referencia directa que anula la 8.0.1 que arrastra PDFsharp, con vulnerabilidades conocidas (GHSA-2fmv-rv2c-59x7 y GHSA-846f-f764-76mx) corregidas en 8.0.2. Solo en Infrastructure. |

Hangfire se usa bajo LGPL-3.0 como biblioteca sin modificar (enlace dinámico por NuGet); no se adquiere ni se usa la edición comercial.

## T387: constancias en PDF y pruebas de extremo a extremo (enmienda 11, research R-224 y R-225)

Aprobados por la persona responsable el 03/12/2026 e instalados por ella. La licencia de QuestPDF se verificó en el `LICENSE.md` del paquete en la caché local de NuGet. Las de npm, en `web/package-lock.json`.

| Paquete | Versión | Licencia | Uso |
|---|---|---|---|
| QuestPDF | 2026.9.2 | QuestPDF Community License v3.0 (propia, de código disponible, no OSI; `LICENSE.md` del paquete) | Constancias en PDF generadas por el servidor (FR-291, T388). Solo en Infrastructure. Para `net10.0` no tiene dependencias de NuGet. Trae sus bibliotecas nativas (`libquestpdf_skia`, `libquestpdf_qpdf`) por plataforma. |
| @playwright/test | 1.65.1 | Apache-2.0 | Pruebas de extremo a extremo de la web (T267). Dependencia de desarrollo en `web/`. Trae `playwright` 1.65.1 y su `playwright-core` 1.65.1 anidado. |
| @axe-core/playwright | 4.14.1 | MPL-2.0 | Revisión de accesibilidad con axe dentro de Playwright (T267). Dependencia de desarrollo en `web/`. Trae `axe-core` 4.14.1 (MPL-2.0). |

**Condiciones de QuestPDF** (R-224):

- La Community License v3.0 permite el uso sin costo a organizaciones con ingresos brutos anuales menores a USD 1 000 000, a instituciones académicas, a organizaciones benéficas y a proyectos de código abierto. **Excluye al sector público y a las entidades de gobierno, salvo las instituciones académicas**, sin importar sus ingresos.
- **Licenciataria**: la persona responsable del proyecto, como operadora del servicio en la nube, con ingresos anuales menores a USD 1 000 000. Las instituciones que usan el servicio no instalan ni ejecutan QuestPDF.
- La API declara `QuestPDF.Settings.License = LicenseType.Community` al registrar el adaptador (T388).
- **Revisión obligatoria**: si algún día el sistema se instala en servidores de una institución pública, o la operadora deja de cumplir el umbral de ingresos, se revisa la licencia antes de desplegar. Las salidas son comprar la licencia que corresponda o pasar a PDFsharp-MigraDoc 6.2.4 (MIT). Si la operadora deja de calificar, la licencia da 90 días de transición.
- El MPL-2.0 de axe es una licencia de copyleft por archivo. Solo obliga a publicar los cambios que se hagan a sus propios archivos, y aquí se usa sin modificar y solo en las pruebas.

**Observación de la instalación**: `@axe-core/playwright` pide `playwright-core >= 1.0.0` como dependencia propia, y npm dejó en la raíz de `node_modules` la versión **1.65.2** (Apache-2.0, publicada el 01/12/2026), que todavía no cumple los 7 días de publicada de R-225. `@playwright/test` usa su copia anidada 1.65.1. Resuelto con aprobación de la persona responsable: `overrides` fija `playwright-core` en 1.65.1 en `web/package.json` y, después de `npm install`, `package-lock.json` tiene una sola copia, la 1.65.1.

## T059: lista de contraseñas comunes

| Dato | Valor |
|---|---|
| Archivo | `src/MesaPartes.Application/Recursos/contrasenas-comunes.txt` |
| Fuente | SecLists (Daniel Miessler), <https://github.com/danielmiessler/SecLists>, carpeta `Passwords/Common-Credentials`: `xato-net-10-million-passwords-1000000.txt` y `Pwdb_top-1000000.txt` (última modificación en origen: 2025-05-08, confirmación `4ff3ff8`). |
| Licencia | MIT (© 2018 Daniel Miessler; texto en el `LICENSE` del repositorio de origen). |
| Entradas | 72 535, una por línea. |
| Preparación | Se unieron las dos listas de un millón de entradas, se pasaron a minúsculas, se conservaron solo las de 12 a 128 caracteres (la política de R-06 ya rechaza las más cortas), se quitaron duplicados y se ordenaron. La comparación de contraseñas debe hacerse también en minúsculas. |
| Descarga | Una sola vez, a mano; el CI no la descarga. |
