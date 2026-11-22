---

description: "Lista de tareas del módulo 1: instituciones, autenticación y casilla electrónica (alcance de la entrega, enmienda 3)"
---

# Tareas: Módulo 1 — Instituciones, autenticación y casilla electrónica

**Entrada**: documentos de diseño en `specs/001-instituciones-auth-casilla/`

**Requisitos previos**: [plan.md](./plan.md), [spec.md](./spec.md), [research.md](./research.md), [data-model.md](./data-model.md), [contracts/openapi.yaml](./contracts/openapi.yaml), [quickstart.md](./quickstart.md) y la constitución v1.0.0.

**Alcance**: esta lista corresponde al alcance recortado por la **enmienda 3** (plazo de entrega alrededor del 6 de diciembre de 2026). No incluye lo marcado como DIFERIDO en la especificación: recuperación del segundo factor por autoservicio con espera de 24 horas (FR-023 parcial), cambio de correo o celular (FR-041), corrección de subdominio con redirección (FR-042), restablecimiento del segundo factor entre superadministradores y su gestión por la interfaz (FR-044 parcial), corrección de DNI y nombres (FR-046) e identidad visual editable por el administrador de la institución (FR-047).

**Pruebas**: obligatorias por el principio V de la constitución. En cada historia, las pruebas derivadas de sus escenarios de aceptación se escriben primero y **deben fallar** antes de la implementación.

**Estado**: borrador para revisión. Ninguna tarea se ejecuta hasta que este documento esté aprobado (principio IX).

## Formato: `- [ ] T### [P] [Marca] [US#] Descripción`

- **T###**: identificador permanente y continuo de las **tareas de implementación**, desde T007. Los commits T000 a T006 ya existentes se conservan. Los commits del proceso de especificación, plan, tareas y enmiendas usan el prefijo **P** (P007, P008, ...), según la convención de `plan.md`. El módulo 2 continuará en **T142**. Todo commit lleva su identificador y un mensaje en español.
- **[P]**: se puede ejecutar en paralelo (archivos distintos y sin depender de tareas incompletas).
- **[US#]**: historia de la especificación a la que pertenece (US1 a US5). Solo en las fases de historias.
- **[APROBACIÓN]**: instala paquetes o herramientas nuevas. Se consulta y se aprueba antes de ejecutarla (`CLAUDE.md`). Va siempre en una tarea propia.
- **[MANUAL]**: acción que debe hacer la persona responsable fuera del código; incluye instrucciones paso a paso. Se puede hacer **en paralelo** al código: este no depende de ellas salvo donde se indica.
- **[OPCIONAL]**: se puede recortar si falta tiempo (ver "Orden de recorte" al final).
- **Cubre**: requerimientos que atiende (FR-xxx, RNF-xx). **Archivos**: rutas que crea o modifica (según la estructura de `plan.md`).
- **Citas de datos**: cuando una tarea implementa campos con restricciones, cita `data-model.md` y la entidad y campo (`entidad.campo`) como definición canónica; la tarea no repite la restricción.

## Historias de usuario del módulo

| Historia | Prioridad | Título | Escenarios que se implementan |
|----------|-----------|--------|-------------------------------|
| US1 | P1 | El superadministrador registra una institución y esta se identifica por su subdominio | 1 a 7 y 9 (el 8 está diferido) |
| US2 | P1 | Un administrado se registra, verifica su correo y celular y obtiene su casilla | 1 a 8 |
| US3 | P1 | Aislamiento total entre instituciones | 1 a 4 |
| US4 | P2 | Acceso seguro: inicio de sesión, recuperación de contraseña y verificación en dos pasos | 1 a 9, 14, 16 (ajustado), 17 y 18 (diferidos: 10 a 13 y 15) |
| US5 | P2 | El administrador de la institución configura áreas, personal, horario y días inhábiles | 1 a 7, 10 y 11 (diferidos: 8 y 9) |

---

## Fase 1: Configuración inicial

**Propósito**: solución, proyectos, pruebas de arquitectura, frontend con los tokens de RNF-14 y flujo de integración continua.

- [x] T007 [APROBACIÓN] Verificar e instalar las herramientas de desarrollo: SDK de .NET 10, plantillas y herramientas de línea de comandos de Aspire 13, Node.js LTS, Docker Desktop y Git. Fijar la versión del SDK. Cubre: principio VI. Archivos: `global.json`.
  - **Decisión aprobada**: SDK fijado en 10.0.401 con `rollForward: latestPatch`; Aspire CLI 13.6.5 como herramienta global; sin plantillas de Aspire (los proyectos se crean a mano); Node.js v26.13.1 (LTS desde el 28 de octubre de 2026), con `"engines": {"node": ">=26"}` en el frontend; Docker 29.5.3 y Git 2.51.2 ya instalados.
- [x] T008 Crear los archivos base de la solución: reglas de estilo, versiones centralizadas de paquetes (`ManagePackageVersionsCentrally`), opciones comunes (nullable, advertencias como errores) y ampliar `.gitignore` (bin, obj, node_modules, cobertura, resultados de Playwright). Cubre: principio VI. Archivos: `.editorconfig`, `Directory.Build.props`, `Directory.Packages.props`, `.gitignore`. Depende de T007.
- [x] T009 Crear la solución `MesaPartes.slnx` y los proyectos `MesaPartes.Domain`, `MesaPartes.Application`, `MesaPartes.Infrastructure` y `MesaPartes.Api` con las referencias de capas del plan (Domain sin referencias; Application solo a Domain; Infrastructure a Application; Api a Application y Infrastructure solo para la composición). Debe abrir y compilar en Visual Studio 2026. Cubre: principio VI. Archivos: `MesaPartes.slnx`, `src/MesaPartes.Domain/MesaPartes.Domain.csproj`, `src/MesaPartes.Application/MesaPartes.Application.csproj`, `src/MesaPartes.Infrastructure/MesaPartes.Infrastructure.csproj`, `src/MesaPartes.Api/MesaPartes.Api.csproj`. Depende de T008.
- [x] T010 Crear `MesaPartes.AppHost` y `MesaPartes.ServiceDefaults` (Aspire 13): recursos de PostgreSQL con volumen de desarrollo, Redis, la API y el frontend de Vite; esqueleto de `ServiceDefaults` con OpenTelemetry básico, comprobaciones de salud y resiliencia por defecto (R-14). Cubre: principio VI, RNF-12. Archivos: `src/MesaPartes.AppHost/Program.cs`, `src/MesaPartes.ServiceDefaults/Extensions.cs`. Depende de T007 y T009.
  - **Decisión aprobada (paquetes)**: AppHost con `Aspire.AppHost.Sdk` 13.6.5, `Aspire.Hosting.PostgreSQL`, `Aspire.Hosting.Redis` y `Aspire.Hosting.JavaScript` 13.6.5. ServiceDefaults con `Microsoft.Extensions.Http.Resilience` 10.11.1, `Microsoft.Extensions.ServiceDiscovery` 10.11.1 y `OpenTelemetry.Extensions.Hosting`, `.Exporter.OpenTelemetryProtocol`, `.Instrumentation.AspNetCore`, `.Instrumentation.Http` e `.Instrumentation.Runtime` 1.21.0. Versiones registradas en `Directory.Packages.props`. Se descartaron las versiones 11.x por ser de .NET 11.
  - **Contraseñas**: la de PostgreSQL la genera Aspire como parámetro secreto (`postgres-password`) y queda en los User Secrets del AppHost; no hay claves en el código.
  - **Notas**: `AspireUseCliBundle=true` en el AppHost (evita la advertencia ASPIRE010). La carpeta `web/` del frontend se crea en T015; hasta entonces el recurso `web` del AppHost no puede arrancar. Las rutas `/health` y `/alive` solo se exponen en `Development`.
  - **Corrección (versión de PostgreSQL)**: el AppHost fija `WithImageTag("18")`. Una sola versión mayor, la 18 (por defecto en Neon, que hoy ofrece de la 14 a la 19), en desarrollo (AppHost), pruebas (Testcontainers, T012) y producción, con imágenes Debian en los tres para que la intercalación y el ordenamiento de texto coincidan. Neon no actualiza de versión mayor de forma automática: crear el proyecto de Neon con la 18.
  - **Corrección (contraseña de PostgreSQL)**: el AppHost no tenía `UserSecretsId`, así que Aspire no podía guardar el parámetro `postgres-password` y generaba una contraseña nueva en cada ejecución; el volumen `mesapartes-postgres-datos` quedaba inicializado con una contraseña distinta y PostgreSQL fallaba con «password authentication failed». Se agregó `UserSecretsId` al `.csproj` y la contraseña (aleatoria, nunca escrita en el repositorio) queda en los User Secrets como `Parameters:postgres-password`. Si el volumen se creó con otra contraseña hay que borrarlo (`docker volume rm mesapartes-postgres-datos`) antes de volver a ejecutar. `src/MesaPartes.AppHost/aspire.config.json` (indica a la CLI de Aspire dónde está el AppHost, sin secretos) se versiona.
- [x] T011 [APROBACIÓN] Instalar los paquetes de pruebas de .NET: xUnit, `Microsoft.AspNetCore.Mvc.Testing`, Testcontainers para PostgreSQL, NetArchTest.Rules y Coverlet (más el generador de informes de cobertura y los analizadores de código del estilo de la solución). Cubre: principio V. Archivos: `Directory.Packages.props`.
  - **Decisión aprobada (paquetes)**: `xunit.v3` 4.0.3, `xunit.runner.visualstudio` 4.0.1, `Microsoft.NET.Test.Sdk` 18.12.0, `Microsoft.AspNetCore.Mvc.Testing` 10.0.15 (se descartó la 11.0.0 por ser de .NET 11), `Testcontainers.PostgreSql` 4.17.0, `NetArchTest.Rules` 1.3.2 y `coverlet.collector` 10.1.1, registrados en `Directory.Packages.props`. ReportGenerator 5.6.1 como herramienta local de .NET (`dotnet-tools.json` en la raíz; se usa con `dotnet reportgenerator`).
  - **Decisión aprobada (analizadores)**: no se instala `Microsoft.CodeAnalysis.NetAnalyzers`; se usan los analizadores incluidos en el SDK con `<AnalysisLevel>latest-recommended</AnalysisLevel>` y `<EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>`, ya configurados en `Directory.Build.props` desde T008.
- [x] T012 [P] Crear los proyectos de prueba `MesaPartes.Domain.Tests`, `MesaPartes.Application.Tests`, `MesaPartes.Api.IntegrationTests` (con el accesorio de PostgreSQL con Testcontainers y el reloj simulado) y `MesaPartes.Architecture.Tests`, e incluirlos en la solución. Cubre: principio V. Archivos: `tests/MesaPartes.Domain.Tests/`, `tests/MesaPartes.Application.Tests/`, `tests/MesaPartes.Api.IntegrationTests/`, `tests/MesaPartes.Architecture.Tests/`, `MesaPartes.slnx`. Depende de T009 y T011.
  - **Notas de implementación**: con el SDK 10 `dotnet test` exige el ejecutor Microsoft.Testing.Platform (`global.json`, sección `test`) y se invoca como `dotnet test --solution MesaPartes.slnx`. `tests/Directory.Build.props` agrega el `using Xunit` implícito (xunit v3 ya no lo trae) y `--ignore-exit-code 8` mientras un proyecto no tenga pruebas (retirar cuando T013, T028 y siguientes las agreguen). El reloj simulado hereda de `TimeProvider`; se adapta a `IReloj` en T028. `AccesorioPostgres` usa la imagen `postgres:18` (corregida desde `postgres:17-alpine`: PostgreSQL 18 es la versión de Neon y del AppHost, y se evita Alpine porque su biblioteca musl cambia la intercalación y el ordenamiento de texto respecto a Debian) y se ampliará con los roles y RLS en T031. No se agregó Npgsql (no aprobado): las pruebas de base de datos usan `psql` del contenedor hasta que T025 apruebe EF Core con Npgsql.
- [x] T013 [P] Escribir las reglas de arquitectura con NetArchTest: capas (Domain sin dependencias; Application solo depende de Domain; Infrastructure implementa interfaces de Application; Api solo contiene controladores, middleware y configuración; sin MediatR ni AutoMapper) y aislamiento (toda entidad con `institucion_id` implementa `IPerteneceAInstitucion` y tiene filtro global; `IgnoreQueryFilters` solo en la lista autorizada). Las reglas de aislamiento pasan de forma vacía hasta que existan entidades. Cubre: principios II, V y VI, FR-033. Archivos: `tests/MesaPartes.Architecture.Tests/ReglasDeCapasTests.cs`, `tests/MesaPartes.Architecture.Tests/ReglasDeAislamientoTests.cs`. Depende de T012.
- [x] T014 [APROBACIÓN] Instalar los paquetes del frontend: React, React Router, TanStack Query, Tailwind CSS 4, shadcn/ui con sus dependencias, React Hook Form, Zod, Vitest y Testing Library, una biblioteca para generar el código QR y el generador de tipos desde OpenAPI. Cubre: principios VI y VII. Archivos: `web/package.json`. Depende de T007.
  - **Decisiones**: (1) QR con `qrcode.react` 4.2.0: dibuja el QR como SVG en el navegador, sin enviar al exterior la URI `otpauth://` (es un secreto) y sin dependencias pesadas; alternativa descartada: `qrcode` 1.5.4 (más pesada y menos natural en React). (2) Tipos desde OpenAPI con `openapi-typescript` 7.13.0 y `openapi-fetch` 0.17.0: solo genera tipos y un cliente liviano, sin código generado que mantener; alternativa descartada: `@hey-api/openapi-ts` 0.99.0 (genera mucho código y aún no tiene versión 1.0). (3) TypeScript 5.9.3 (última 5.x): `openapi-typescript` 7.13.0 solo declara `typescript ^5.x`; se actualizará a 6 o 7 cuando declare compatibilidad. Nunca se usó `--force` ni `--legacy-peer-deps`.
  - **Notas de instalación**: versiones exactas (`--save-exact`), `"engines": {"node": ">=26"}` y `web/package-lock.json` versionado para que el CI use `npm ci`. `dependencies` solo lleva lo que corre en el navegador; Tailwind, `tw-animate-css`, Vite, TypeScript, tipos, Vitest, Testing Library, jsdom, y `openapi-typescript` van en `devDependencies`. La CLI de shadcn no se instala: arrastra `minimatch` vulnerable (GHSA-g3hv-75wg-m249) por `ts-morph` y solo se usa para generar componentes; se ejecuta bajo demanda con `npx shadcn@4.23.0` (versión fija). Se agregó `@testing-library/dom` 10.4.2 (peer obligatorio de Testing Library). Vite 8.3.8, `@vitejs/plugin-react` 6.3.0 y `@types/node` 26.6.6 se instalaron aquí por adelantado para T015. `npm audit`: 0 vulnerabilidades.
- [x] T015 Crear el esqueleto del frontend con Vite, React y TypeScript con la estructura del plan (`areas/`, `componentes/`, `api/`, `estilos/`, `rutas/`) y la integración con el AppHost. Cubre: principio VI. Archivos: `web/vite.config.ts`, `web/tsconfig.json`, `web/index.html`, `web/src/main.tsx`. Depende de T010 y T014.
  - **Notas de implementación**: el AppHost ya declaraba `AddViteApp("web", "../../web")` (T010); `vite.config.ts` toma el puerto de `PORT` y reenvía `/api` a la dirección `services__api__http__0` que Aspire inyecta. Scripts: `dev`, `build` (tipos + Vite), `typecheck` y `test` (`vitest run --passWithNoTests`, entorno jsdom, hasta que T017 agregue la primera prueba). Alias `@` hacia `src/`. `estilos/index.css` solo importa Tailwind; los tokens de RNF-14 llegan en T016. Las carpetas del plan que aún no tienen código llevan `.gitkeep`. Verificado: `npm run build` y `npm run typecheck` sin errores; el arranque con Aspire no se comprobó en esta tarea. Corrección: la dirección de la API por defecto de `vite.config.ts` (fuera de Aspire) pasó a `http://localhost:57138`, el puerto http de `launchSettings.json`.
- [x] T016 [P] Definir los tokens de diseño de RNF-14 como configuración de Tailwind (colores base, apoyos derivados, tipografías Libre Baskerville y Source Serif 4, tamaños y radios) y las clases de sello y filete, tal como están en el plan. Cubre: RNF-14. Archivos: `web/src/estilos/tokens.css`, `web/src/estilos/componentes.css`. Depende de T015.
- [x] T017 [P] Prueba automatizada de contraste de la paleta: verifica que las combinaciones de texto y fondo de RNF-14 alcanzan 4,5:1 y que el dorado no se usa para texto. Cubre: RNF-14, FR-006. Archivos: `web/src/estilos/contraste.test.ts`. Depende de T016.
- [x] T018 [APROBACIÓN] Elegir e instalar el linter de OpenAPI (propuesta: Spectral) como dependencia de desarrollo del repositorio. Cubre: RNF-12. Archivos: `package.json` de la raíz o `tools/openapi-lint/package.json`.
- [x] T019 Crear el conjunto de reglas del linter con la regla personalizada que prohíbe datos personales (dni, correo, celular, nombres) y tokens en rutas y parámetros de consulta, más contratos de ejemplo con y sin infracción que prueban la regla. El contrato actual debe pasar. Cubre: RNF-12, FR-035. Archivos: `tools/openapi-lint/reglas.yaml`, `tools/openapi-lint/pruebas/infraccion.yaml`, `tools/openapi-lint/pruebas/correcto.yaml`, `tools/openapi-lint/pruebas/reglas.test.mjs`, `tools/openapi-lint/.npmrc`. Depende de T018.
- [x] T020 [P] Crear el validador de commits: cada mensaje debe empezar por un identificador de tarea o de proceso que cumpla el patrón `^(P|T)[0-9]{3}` y estar en español; se ejecuta en el flujo de integración continua y como gancho opcional local. Se documenta la convención de `plan.md` (prefijo P para el proceso, prefijo T para la implementación). Cubre: principio VIII. Archivos: `.github/scripts/validar-commits.ps1`.
- [x] T021 Crear el flujo de integración continua en GitHub Actions: compilar, ejecutar pruebas unitarias, de integración y de arquitectura, medir cobertura con umbral de 70 %, pruebas del frontend, linter de OpenAPI (T019) y validador de commits (T020). **Cómo se mide la cobertura**: umbral de 70 % de líneas, bloqueante, calculado solo sobre los ensamblados `MesaPartes.Domain` y `MesaPartes.Application` (los de Infrastructure, Api, AppHost y ServiceDefaults quedan fuera); se excluye el código generado (`[GeneratedCode]`, `*.g.cs`, `*.Designer.cs`), las migraciones y `Program.cs`. Como `dotnet test` usa Microsoft.Testing.Platform y este no admite el recolector de Coverlet, el flujo ejecuta cada proyecto de `tests/` con `dotnet vstest --collect:"XPlat Code Coverage"` (`coverlet.collector`), unifica los informes con ReportGenerator (`dotnet-tools.json`), sube el informe HTML como artefacto con retención de 14 días y falla si el porcentaje es menor que 70; mientras Domain y Application no tengan líneas medibles el umbral emite un aviso y no falla. Además valida los commits en Pull Requests y en ramas distintas de main (rango `origin/main..HEAD`, `fetch-depth: 0`), ejecuta `npm audit --audit-level=high` en `web/` y en `tools/openapi-lint/`, compila el frontend con `npm run build` después de sus pruebas, y usa permisos mínimos (`contents: read`), `concurrency` y acciones fijadas por hash de commit. Cubre: principio V, flujo de calidad. Archivos: `.github/workflows/ci.yml`. Depende de T012, T015, T019 y T020.
- [x] T022 [P] Crear el flujo de análisis de CodeQL para C# y JavaScript/TypeScript. **Nota**: el trabajo lleva la condición `if: ${{ !github.event.repository.private }}` porque GitHub no permite code scanning en repositorios privados de una cuenta personal sin GitHub Code Security; mientras el repositorio sea privado el análisis se omite, y se ejecuta solo al hacerlo público o al contratar GitHub Code Security. Cubre: principio III. Archivos: `.github/workflows/codeql.yml`.
- [x] T023 [P] Configurar Dependabot para NuGet, npm y GitHub Actions. Cubre: principio III. Archivos: `.github/dependabot.yml`.
- [ ] T024 [MANUAL] Configurar los ajustes del repositorio en GitHub. Cubre: flujo de calidad.
  1. En GitHub, abrir el repositorio y entrar en *Settings → Branches*; crear una regla para `main` que exija pull request y que los chequeos del flujo `ci.yml` pasen antes de combinar; impedir envíos directos.
  2. En *Settings → Code security*, activar *Dependabot alerts*, *Dependabot security updates*, *Secret scanning* con *Push protection* y *Code scanning* (el análisis lo hace `codeql.yml`).
  3. En *Settings → Actions → General*, dejar los permisos del `GITHUB_TOKEN` en solo lectura por defecto.
  4. Confirmar que los nombres de los chequeos requeridos coinciden con los trabajos de `ci.yml`.
  5. Avisar cuando esté hecho. Los secretos del repositorio se agregan más adelante, en T138.

**Punto de control**: la solución compila, las pruebas de arquitectura pasan y el flujo de integración continua corre en verde con proyectos vacíos.

---

## Fase 2: Prueba de concepto de Identity con datos cifrados (R-04)

**Propósito**: validar, antes de construir el resto, que ASP.NET Core Identity puede trabajar con datos personales cifrados e índices ciegos. Es la parte técnicamente más riesgosa del módulo.

**⚠️ CRÍTICO**: las tareas de usuarios de la fase 3 (T035 en adelante, en lo referente a Identity) no comienzan hasta que T027 apruebe el resultado.

- [ ] T025 [APROBACIÓN] Instalar los paquetes base del backend: EF Core 10 con Npgsql, ASP.NET Core Identity con EF Core, FluentValidation, `Microsoft.Extensions.Http.Resilience`, HybridCache y el cliente de Redis. Cubre: principio VI. Archivos: `Directory.Packages.props`, `src/MesaPartes.Infrastructure/MesaPartes.Infrastructure.csproj`, `src/MesaPartes.Application/MesaPartes.Application.csproj`. Depende de T011.
- [ ] T026 Construir la prueba de concepto de R-04 con PostgreSQL real (Testcontainers) y una clave maestra local de prueba: cifrado de sobre AES-256-GCM, `ILookupProtector` que cifra los campos protegidos y los valores de tokens, `ILookupNormalizer` que devuelve el índice ciego HMAC-SHA256 por institución, almacén de usuarios con DNI como nombre de usuario e índices únicos compuestos y parciales para `institucion_id` nulo (según `data-model.md` `usuarios.dni_idx`, `usuarios.correo_idx` e `usuarios.institucion_id`), `PasswordHasher`, TOTP y códigos de recuperación de Identity. El código es provisional y vive donde se promoverá si el resultado es positivo. Cubre: FR-007, FR-010, FR-011, FR-018, FR-020, FR-023, FR-034, FR-038. Archivos: `src/MesaPartes.Infrastructure/Identidad/` (protector, normalizador, almacén), `tests/MesaPartes.Api.IntegrationTests/PocIdentidad/`. Depende de T025.
  - **Criterio de éxito** (todos deben cumplirse): (1) en la base de datos, `dni`, `nombres`, `correo`, `celular`, la clave del autenticador y los códigos de recuperación no contienen texto legible (consulta directa); (2) inicio de sesión con DNI y contraseña funciona a través de Identity; (3) unicidad de DNI y de correo por institución, y para cuentas con `institucion_id` nulo, comprobada con intentos de duplicado; (4) el mismo DNI se crea en dos instituciones; (5) un valor cifrado copiado a otra fila o institución no se descifra (datos asociados); (6) TOTP: configurar, validar, no aceptar el mismo código dos veces en la misma ventana, y códigos de recuperación de un solo uso; (7) bloqueo tras 5 intentos fallidos; (8) búsqueda exacta por DNI sin descifrar filas; (9) los registros de EF Core e Identity no contienen datos personales; (10) inicio de sesión con p95 menor de 1,5 s en una prueba local con 10 000 usuarios.
  - **Contingencia** (si no se cumplen (1) a (6) en tres días de trabajo; con el plazo de la entrega, en **un día y medio**): usar el plan B de R-04: conservar solo `PasswordHasher`, el proveedor TOTP y el generador de códigos de recuperación de Identity, con un almacén propio de usuarios sin `UserManager`; registrar la decisión como enmienda de `research.md` (R-04) y de `plan.md`, y volver a evaluar T035 y T063 antes de continuar.
- [ ] T027 Puerta de decisión: documentar el resultado de la prueba de concepto (cada criterio con su evidencia y las mediciones), registrar la decisión (continuar con Identity completo o aplicar la contingencia) en `research.md` R-04 y obtener la aprobación explícita de la persona responsable antes de seguir. Cubre: principios III y IX. Archivos: `specs/001-instituciones-auth-casilla/research.md`, `specs/001-instituciones-auth-casilla/plan.md`. Depende de T026.

**Punto de control**: decisión aprobada sobre Identity; recién entonces siguen las tareas de usuarios de la fase 3.

---

## Fase 3: Fundamentos (bloquean todas las historias)

**Propósito**: infraestructura común que toda historia necesita: multiinstitución, cifrado, auditoría, mensajería con bandeja de salida, caché, sesiones y autenticación base, invitaciones, API base y frontend base.

**⚠️ CRÍTICO**: ninguna historia comienza hasta completar esta fase. Se incluyen aquí las sesiones, el inicio de sesión con segundo factor y el núcleo de invitaciones porque el superadministrador de la historia 1 los necesita (FR-043, FR-001); la historia 4 completa el resto del acceso seguro.

### Multiinstitución: persistencia, filtros y Row-Level Security

- [ ] T028 [P] Crear las bases compartidas del dominio con sus pruebas unitarias: `IReloj`, tipo `Resultado` y errores de dominio, interfaz `IPerteneceAInstitucion` e identificadores UUID v7. Cubre: principios II y VI, FR-033. Archivos: `src/MesaPartes.Domain/Compartido/`, `tests/MesaPartes.Domain.Tests/Compartido/`. Depende de T012.
- [ ] T029 Escribir las pruebas de integración de aislamiento a nivel de base de datos (deben fallar hasta T038): lectura y escritura cruzada con la variable de institución de otra; `IgnoreQueryFilters` devuelve cero filas por RLS; SQL directo con el rol de aplicación y la variable de otra institución; variable ausente devuelve cero filas; el contexto de plataforma no lee tablas de institución; la variable no sobrevive entre solicitudes del grupo de conexiones. Cubre: FR-033, RNF-13, principio II. Archivos: `tests/MesaPartes.Api.IntegrationTests/Aislamiento/RlsTests.cs`, `tests/MesaPartes.Api.IntegrationTests/Aislamiento/FiltrosDeEfTests.cs`. Depende de T012.
- [ ] T030 Crear el `DbContext` base: convenciones `snake_case`, UUID v7, puerto `IContextoDeInstitucion` en Application con su implementación de ámbito de solicitud y filtros globales de EF Core por `institucion_id` para toda entidad `IPerteneceAInstitucion`. Cubre: FR-033, principio II. Archivos: `src/MesaPartes.Infrastructure/Persistencia/MesaPartesDbContext.cs`, `src/MesaPartes.Application/Puertos/IContextoDeInstitucion.cs`, `src/MesaPartes.Api/Middleware/ContextoDeInstitucion.cs`. Depende de T025 y T028.
- [ ] T031 Crear el script de roles de base de datos (`mpv_migrador`, `mpv_app` sin `BYPASSRLS` y sin ser dueño de las tablas, `mpv_hangfire`), el interceptor de conexión que establece `app.institucion_id` y `app.contexto` con parámetros al abrir cada conexión, el asistente de migraciones para habilitar y forzar RLS con la política de falla cerrada, y el uso de los roles en los accesorios de Testcontainers. Prohibir `No Reset On Close`. Cubre: FR-033, RNF-13, principio II. Archivos: `src/MesaPartes.Infrastructure/Persistencia/Scripts/roles.sql`, `src/MesaPartes.Infrastructure/Persistencia/InterceptorDeConexion.cs`, `src/MesaPartes.Infrastructure/Persistencia/AyudaRls.cs`, `tests/MesaPartes.Api.IntegrationTests/Soporte/AccesorioPostgres.cs`. Depende de T030.
- [ ] T032 Implementar la resolución de institución: función SQL `resolver_subdominio`, servicio `IResolutorDeInstitucion` y middleware que lee `X-Forwarded-Host`, valida el secreto de origen del Worker con comparación de tiempo constante, rechaza anfitriones ajenos al dominio, y produce los contextos plataforma (`admin`) e institución, `404` ante un subdominio desconocido y `403` ante una institución desactivada (R-01, R-02; sin historial ni redirección, FR-042 diferido); incluye pruebas unitarias del análisis del anfitrión y de los nombres reservados. Cubre: FR-004, FR-005, FR-043. Archivos: `src/MesaPartes.Infrastructure/Persistencia/Scripts/resolver_subdominio.sql`, `src/MesaPartes.Application/Puertos/IResolutorDeInstitucion.cs`, `src/MesaPartes.Api/Middleware/ResolucionDeInstitucionMiddleware.cs`, `tests/MesaPartes.Application.Tests/Instituciones/ResolucionDeAnfitrionTests.cs`. Depende de T030 y T031.
- [ ] T033 [P] Configurar en EF Core la entidad `instituciones` según `data-model.md` (`instituciones.nombre`, `instituciones.tipo`, `instituciones.subdominio`, `instituciones.estado`, `instituciones.logotipo_clave`, `instituciones.color_institucional`), con el subdominio único y la restricción `CHECK` de nombres reservados. Cubre: FR-001, FR-002, FR-003. Archivos: `src/MesaPartes.Infrastructure/Persistencia/Configuraciones/InstitucionConfiguracion.cs`. Depende de T030.
- [ ] T034 [P] Configurar en EF Core las entidades `claves_institucion` y `textos_legales` según `data-model.md` (`claves_institucion.institucion_id`, `claves_institucion.version`, `claves_institucion.es_activa`, `claves_institucion.dek_envuelta`, `claves_institucion.clave_indice_envuelta`, `claves_institucion.retirada_en`, `textos_legales.tipo`, `textos_legales.version`, `textos_legales.titulo`, `textos_legales.contenido`, `textos_legales.contenido_hash`, `textos_legales.vigente_desde`), con clave primaria `(institucion_id, version)` y una sola versión activa por institución, y un texto legal único por tipo y versión. Cubre: FR-015, FR-034, principio III. Archivos: `src/MesaPartes.Infrastructure/Persistencia/Configuraciones/ClaveInstitucionConfiguracion.cs`, `src/MesaPartes.Infrastructure/Persistencia/Configuraciones/TextoLegalConfiguracion.cs`. Depende de T030.
- [ ] T035 Configurar la entidad `usuarios` de Identity según `data-model.md` y la decisión de T027 (`usuarios.institucion_id`, `usuarios.dni`, `usuarios.dni_idx`, `usuarios.nombres`, `usuarios.correo`, `usuarios.correo_idx`, `usuarios.celular`, `usuarios.correo_verificado`, `usuarios.celular_verificado`, `usuarios.hash_contrasena`, `usuarios.sello_seguridad`, `usuarios.clave_autenticador`, `usuarios.segundo_factor_activo`, `usuarios.intentos_fallidos`, `usuarios.bloqueado_hasta`, `usuarios.estado`, `usuarios.es_superadministrador`, `usuarios.contrasena_cambiada_en`), con los índices únicos de institución y los índices únicos parciales para `institucion_id` nulo; promover el código de T026. Cubre: FR-007 a FR-011, FR-018 a FR-023, FR-034, FR-038, FR-044. Archivos: `src/MesaPartes.Infrastructure/Persistencia/Configuraciones/UsuarioConfiguracion.cs`, `src/MesaPartes.Infrastructure/Identidad/`. Depende de T027, T030 y T042.
- [ ] T036 [P] Configurar en EF Core las entidades `sesiones`, `codigos_verificacion` y `mensajes_salientes` según `data-model.md` (`sesiones.estado`, `sesiones.creada_en`, `sesiones.ultimo_uso`, `sesiones.expira_inactividad`, `sesiones.expira_absoluta`, `sesiones.revocada_en`, `sesiones.motivo_revocacion`, `codigos_verificacion.canal`, `codigos_verificacion.proposito`, `codigos_verificacion.codigo_hash`, `codigos_verificacion.intentos`, `codigos_verificacion.expira_en`, `codigos_verificacion.usado_en`, `codigos_verificacion.usuario_id`, `codigos_verificacion.registro_pendiente_id`, `codigos_verificacion.invitacion_id`, `mensajes_salientes.canal`, `mensajes_salientes.plantilla`, `mensajes_salientes.destinatario`, `mensajes_salientes.parametros`, `mensajes_salientes.estado`, `mensajes_salientes.intentos`, `mensajes_salientes.enviado_en`). Cubre: FR-009, FR-013, FR-018, FR-035, FR-045. Archivos: `src/MesaPartes.Infrastructure/Persistencia/Configuraciones/SesionConfiguracion.cs`, `src/MesaPartes.Infrastructure/Persistencia/Configuraciones/CodigoVerificacionConfiguracion.cs`, `src/MesaPartes.Infrastructure/Persistencia/Configuraciones/MensajeSalienteConfiguracion.cs`. Depende de T030.
- [ ] T037 [P] Configurar la entidad `invitaciones` según `data-model.md` (`invitaciones.nombres`, `invitaciones.correo`, `invitaciones.rol`, `invitaciones.correo_idx`, `invitaciones.token_hash`, `invitaciones.expira_en`, `invitaciones.usada_en`, `invitaciones.usuario_id`, `invitaciones.area_id`, `invitaciones.creada_por`). Cubre: FR-001, FR-028, FR-048. Archivos: `src/MesaPartes.Infrastructure/Persistencia/Configuraciones/InvitacionConfiguracion.cs`. Depende de T030.
- [ ] T038 Generar la migración inicial de las entidades de T033 a T037 con sus políticas RLS y permisos por rol; las pruebas de T029 deben pasar. Cubre: FR-033, RNF-13, principio II. Archivos: `src/MesaPartes.Infrastructure/Persistencia/Migraciones/`. Depende de T029, T031 y T033 a T037.
- [ ] T039 [MANUAL] Crear el proyecto de PostgreSQL en Neon para el entorno de pruebas. Cubre: principio II, R-17.
  1. Entrar en neon.tech, iniciar sesión (o crear la cuenta) y crear un proyecto llamado `mesa-partes-pruebas`; elegir la región más cercana y la versión estable más reciente de PostgreSQL.
  2. Crear la base de datos `mesapartes` en la rama principal del proyecto.
  3. En el editor SQL de Neon, ejecutar el script `roles.sql` de T031 con el rol propietario: crea `mpv_migrador`, `mpv_app` (sin `BYPASSRLS`) y `mpv_hangfire`. Asignar contraseñas largas y distintas a cada rol (generarlas con un gestor de contraseñas).
  4. En *Connection Details* copiar **dos** cadenas para cada rol: la **directa** (sin `-pooler` en el nombre del servidor) y la que usa el pooler. Exigir SSL (`sslmode=require`).
  5. Guardar las cadenas en los secretos locales (`ConnectionStrings:Directa` y `ConnectionStrings:Pooler`, sin subirlas al repositorio). La aplicación y Hangfire deben usar siempre la **directa**: el pooler de Neon trabaja en modo de transacción y no conserva las variables de sesión que usa RLS ni los bloqueos de Hangfire.
  6. Anotar los límites del plan contratado (apagado por inactividad, número de conexiones) y avisar para ejecutar T040.
- [ ] T040 Verificar contra Neon con una categoría de pruebas `Cloud` (se ejecuta a mano, no en el flujo): RLS con la conexión directa, el interceptor, la migración y el servidor de Hangfire; comprobar que con la conexión del pooler las variables de sesión no son confiables. Registrar la decisión (usar siempre la conexión directa, y `SET LOCAL` por transacción como alternativa) como R-23 en `research.md`. Cubre: FR-033, RNF-13, principio II. Archivos: `tests/MesaPartes.Api.IntegrationTests/Nube/NeonTests.cs`, `specs/001-instituciones-auth-casilla/research.md`. Depende de T038 y T039.

### Cifrado de campos e índices ciegos

- [ ] T041 [P] Escribir las pruebas unitarias del cifrado (deben fallar hasta T042): ida y vuelta, rechazo con datos asociados distintos, rechazo de valores alterados, nonce único, versión de clave en el encabezado, índice ciego determinista por institución y distinto entre instituciones, y normalización de DNI y correo. Cubre: FR-034, principio III. Archivos: `tests/MesaPartes.Application.Tests/Cifrado/ProtectorDeDatosTests.cs`, `tests/MesaPartes.Application.Tests/Cifrado/IndiceCiegoTests.cs`. Depende de T012.
- [ ] T042 Implementar el cifrado de sobre AES-256-GCM: puertos `IProtectorDeDatos` e `IProveedorDeClaves`, proveedor de claves local (clave maestra desde secretos de usuario), repositorio de `claves_institucion` con versiones conservadas, caché de claves de datos solo en memoria con vida de 10 minutos, índice ciego HMAC-SHA256 y constructor de datos asociados `institucion_id|tabla|columna|id_fila` (R-05). Cubre: FR-034, principio III. Archivos: `src/MesaPartes.Application/Puertos/IProtectorDeDatos.cs`, `src/MesaPartes.Application/Puertos/IProveedorDeClaves.cs`, `src/MesaPartes.Infrastructure/Cifrado/`. Depende de T034 y T041.
- [ ] T043 Conectar el cifrado con EF Core: convertidores de valor para las columnas cifradas, interceptor de `SaveChanges` que calcula los índices ciegos y prueba de integración que comprueba que las columnas de datos personales no son legibles en la base. Cubre: FR-034, principio III. Archivos: `src/MesaPartes.Infrastructure/Cifrado/ConvertidoresDeValor.cs`, `src/MesaPartes.Infrastructure/Persistencia/InterceptorDeIndicesCiegos.cs`, `tests/MesaPartes.Api.IntegrationTests/Cifrado/ColumnasCifradasTests.cs`. Depende de T035, T038 y T042.
- [ ] T044 [MANUAL] Generar los secretos de desarrollo locales con User Secrets. Cubre: principio III.
  1. Desde la raíz del repositorio, ejecutar `dotnet user-secrets init --project src/MesaPartes.Api` (y repetir para `src/MesaPartes.AppHost` si Aspire lo necesita).
  2. En PowerShell, generar cada clave de 256 bits con `$b = New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b)`.
  3. Guardar con `dotnet user-secrets set "Cifrado:ClaveMaestraLocal" "<valor>" --project src/MesaPartes.Api`; hacer lo mismo con `Worker:SecretoOrigen` y `Auditoria:ClaveHuella` (un valor distinto para cada una).
  4. Guardar los correos de los dos primeros superadministradores de desarrollo en `Plataforma:SuperadministradoresIniciales` (separados por coma).
  5. No copiar ningún valor al repositorio ni a mensajes de commit. Avisar cuando esté hecho.
- [ ] T045 [APROBACIÓN] Instalar el SDK de claves de Azure Key Vault y la autenticación de Azure (`Azure.Identity`). Cubre: principio III, R-05. Archivos: `Directory.Packages.props`, `src/MesaPartes.Infrastructure/MesaPartes.Infrastructure.csproj`. Depende de T025.
- [ ] T046 [MANUAL] Preparar Azure y Azure Key Vault. Cubre: principio III, R-05, R-17.
  1. Iniciar sesión en el portal de Azure con la suscripción del proyecto (por ejemplo la de estudiantes) y crear un grupo de recursos `rg-mesapartes`.
  2. Crear un Key Vault `kv-mesapartes-<sufijo>` con el modelo de permisos por roles (RBAC) y la protección contra borrado activada.
  3. Asignar a tu usuario los roles *Key Vault Crypto Officer* y *Key Vault Secrets Officer* sobre ese vault para el desarrollo.
  4. Crear una clave RSA `kek-mesapartes` (3072 bits) con operaciones de envolver y desenvolver clave; es la clave maestra del cifrado de sobre.
  5. Crear los secretos del vault: `worker-secreto-origen` y `auditoria-clave-huella` (valores distintos de los de desarrollo).
  6. Instalar la CLI de Azure, ejecutar `az login` y comprobar el acceso al vault; anotar su URI.
  7. Más adelante (T138) se concederán los roles *Key Vault Crypto User* y *Secrets User* a la identidad administrada del backend. Avisar cuando esté hecho.
- [ ] T047 Implementar el adaptador `ProveedorDeClavesKeyVault` (envolver y desenvolver con la clave maestra, autenticación con identidad administrada o credenciales locales), la selección del proveedor por entorno y una prueba con un doble del servicio de claves. Cubre: FR-034, principio III. Archivos: `src/MesaPartes.Infrastructure/Cifrado/ProveedorDeClavesKeyVault.cs`, `src/MesaPartes.Api/Configuracion/CifradoConfiguracion.cs`, `tests/MesaPartes.Application.Tests/Cifrado/ProveedorDeClavesKeyVaultTests.cs`. Depende de T042, T045 y T046.

### Auditoría

- [ ] T048 [P] Escribir las pruebas de auditoría (deben fallar hasta T049): inserción permitida, `UPDATE` y `DELETE` rechazados para el rol de la aplicación, huella de origen como HMAC y nunca la IP, ausencia de datos personales en las filas y lectura por institución con RLS. Cubre: FR-036, R-12. Archivos: `tests/MesaPartes.Api.IntegrationTests/Auditoria/AuditoriaTests.cs`, `tests/MesaPartes.Domain.Tests/Auditoria/CatalogoDeAccionesTests.cs`. Depende de T012.
- [ ] T049 Implementar la auditoría: entidad `EventoDeAuditoria` y catálogo de acciones del modelo de datos, puerto `IRegistroDeAuditoria`, configuración de `auditoria` (`auditoria.accion`, `auditoria.resultado`, `auditoria.motivo`, `auditoria.huella_origen`, `auditoria.correlacion_id`), huella con HMAC y clave de plataforma, vista de plataforma sin datos personales, permisos de solo inserción y migración. Cubre: FR-036, RNF-12. Archivos: `src/MesaPartes.Domain/Auditoria/`, `src/MesaPartes.Application/Auditoria/`, `src/MesaPartes.Infrastructure/Persistencia/Configuraciones/AuditoriaConfiguracion.cs`, `src/MesaPartes.Infrastructure/Persistencia/Migraciones/`. Depende de T038, T042 y T048.

### Mensajería, bandeja de salida y códigos de verificación

- [ ] T050 [APROBACIÓN] Instalar Hangfire y su almacenamiento para PostgreSQL. Cubre: R-13. Archivos: `Directory.Packages.props`, `src/MesaPartes.Infrastructure/MesaPartes.Infrastructure.csproj`. Depende de T025.
- [ ] T051 [P] Escribir las pruebas de la bandeja de salida (deben fallar hasta T052 y T053): el mensaje se guarda en la misma transacción del cambio, el trabajo lo envía con reintentos, los argumentos del trabajo solo llevan identificadores, el destinatario y los parámetros quedan cifrados y los adaptadores falsos capturan el mensaje. Cubre: FR-035, R-08. Archivos: `tests/MesaPartes.Api.IntegrationTests/Mensajeria/BandejaDeSalidaTests.cs`. Depende de T012.
- [ ] T052 Implementar los puertos `IEnviadorDeCorreo` e `IEnviadorDeSms`, la bandeja de salida con el trabajo de Hangfire (servidor con el rol `mpv_hangfire`, reintentos con retroceso exponencial y trabajos idempotentes que fijan el contexto de institución), y las plantillas de mensajes en español sin datos personales innecesarios. Cubre: FR-035, R-08, R-13. Archivos: `src/MesaPartes.Application/Puertos/IEnviadorDeCorreo.cs`, `src/MesaPartes.Application/Puertos/IEnviadorDeSms.cs`, `src/MesaPartes.Infrastructure/Mensajeria/BandejaDeSalida.cs`, `src/MesaPartes.Infrastructure/TareasEnSegundoPlano/EnvioDeMensajesJob.cs`, `src/MesaPartes.Infrastructure/Mensajeria/Plantillas/`. Depende de T036, T038, T050 y T051.
- [ ] T053 [P] Implementar los adaptadores falsos de correo y SMS (guardan el mensaje en memoria y en una tabla de desarrollo), el endpoint `GET /dev/mensajes` disponible solo en `Development`, y el constructor de enlaces que coloca el token en el fragmento de la URL (`/invitacion#token=...`, `/restablecer-contrasena#token=...`). Cubre: FR-035, RNF-12. Archivos: `src/MesaPartes.Infrastructure/Mensajeria/Falsos/`, `src/MesaPartes.Application/Puertos/IConstructorDeEnlaces.cs`, `src/MesaPartes.Api/Controladores/DesarrolloController.cs`, `tests/MesaPartes.Application.Tests/Mensajeria/ConstructorDeEnlacesTests.cs`. Depende de T052.
- [ ] T054 [P] Escribir las pruebas unitarias del servicio de códigos (deben fallar hasta T055): código de 6 dígitos generado con aleatoriedad criptográfica, guardado solo como hash, vigencia de 10 minutos, máximo 5 intentos, un solo uso, el código nuevo invalida el anterior, espera de 45 segundos entre reenvíos y máximo 5 reenvíos por hora por destino con contadores en base de datos. Cubre: FR-009, FR-013, R-06. Archivos: `tests/MesaPartes.Application.Tests/Codigos/CodigosDeVerificacionTests.cs`. Depende de T012.
- [ ] T055 Implementar el servicio `ICodigosDeVerificacion` con los parámetros de `SeguridadOptions` (R-06) y los contadores de límite en PostgreSQL. Cubre: FR-009, FR-013. Archivos: `src/MesaPartes.Application/Puertos/ICodigosDeVerificacion.cs`, `src/MesaPartes.Application/Codigos/CodigosDeVerificacion.cs`, `src/MesaPartes.Application/Compartido/SeguridadOptions.cs`, `src/MesaPartes.Infrastructure/Persistencia/CodigosRepositorio.cs`. Depende de T036, T038, T052 y T054.

### Caché

- [ ] T056 Configurar HybridCache con Redis (claves siempre calificadas por institución, tiempos de vida y etiquetas de invalidación de R-10, degradación a memoria si Redis cae) y sus pruebas de integración con un contenedor de Redis. Cubre: R-10, principio VI. Archivos: `src/MesaPartes.Infrastructure/Cache/CacheConfiguracion.cs`, `src/MesaPartes.Application/Puertos/ICacheDeInstitucion.cs`, `tests/MesaPartes.Api.IntegrationTests/Cache/CacheTests.cs`. Depende de T025 y T030.
- [ ] T057 [MANUAL] Crear la base de Redis en Upstash. Cubre: R-10, R-17.
  1. Entrar en upstash.com, iniciar sesión o crear la cuenta y elegir *Create Database* (Redis).
  2. Nombrar la base `mesa-partes-pruebas`, elegir la región más cercana a la de Neon y activar TLS.
  3. Copiar el *endpoint* y la contraseña y armar la cadena `rediss://default:<contraseña>@<endpoint>:6379`.
  4. Guardarla en los secretos locales como `ConnectionStrings:Redis`, sin subirla al repositorio.
  5. Revisar los límites del plan (comandos por día, tamaño máximo y política de expulsión) y anotarlos. Avisar para ejecutar T058.
- [ ] T058 Verificar HybridCache contra Upstash con una categoría de pruebas `Cloud` y registrar los límites, la latencia medida y la decisión de usarlo como caché distribuido en R-23 de `research.md`. Cubre: R-10. Archivos: `tests/MesaPartes.Api.IntegrationTests/Nube/UpstashTests.cs`, `specs/001-instituciones-auth-casilla/research.md`. Depende de T056 y T057.

### Sesiones y autenticación base

- [ ] T059 [APROBACIÓN] Elegir e incorporar la lista de contraseñas comunes (fuente y licencia) que se usará para rechazar contraseñas débiles. Cubre: FR-007, R-06. Archivos: `src/MesaPartes.Application/Recursos/contrasenas-comunes.txt`, `docs/licencias.md`.
- [ ] T060 [P] Escribir las pruebas de sesiones (deben fallar hasta T061): atributos de la cookie `__Host-mpv_sesion`, validación con caché, revocación por usuario e institución, vigencias por rol (R-03), estados de la sesión, rechazo de una sesión de otra institución y verificación CSRF (`X-Requested-With` y `Sec-Fetch-Site`). Cubre: FR-018, FR-045, FR-043. Archivos: `tests/MesaPartes.Api.IntegrationTests/Sesiones/SesionesTests.cs`. Depende de T012.
- [ ] T061 Implementar las sesiones de servidor: servicio de sesiones, autenticación por cookie con el identificador opaco, validación con HybridCache y revocación por etiqueta, filtro CSRF, estados `pendiente_segundo_factor`, `pendiente_configurar` y `activa`, y autorización por rol. Cubre: FR-018, FR-024, FR-025, FR-045. Archivos: `src/MesaPartes.Application/Autenticacion/Sesiones.cs`, `src/MesaPartes.Infrastructure/Identidad/SesionesRepositorio.cs`, `src/MesaPartes.Api/Configuracion/AutenticacionConfiguracion.cs`, `src/MesaPartes.Api/Middleware/ProteccionCsrfMiddleware.cs`. Depende de T036, T038, T056 y T060.
- [ ] T062 [P] Escribir las pruebas de la autenticación base (deben fallar hasta T063): inicio de sesión con DNI y contraseña con mensaje genérico ante error, paso al segundo factor, configuración del autenticador con URI y clave manual, confirmación con código y entrega única de 10 códigos de recuperación, y sesión que solo permite configurar el segundo factor para personal y superadministradores. Cubre: FR-018, FR-022, FR-023, FR-043. Archivos: `tests/MesaPartes.Api.IntegrationTests/Autenticacion/AutenticacionBaseTests.cs`. Depende de T012.
- [ ] T063 Implementar la autenticación base con Identity según la decisión de T027: política de contraseña (12 a 128 caracteres, lista de comunes, sin contener el DNI), `POST /auth/iniciar-sesion`, `POST /auth/segundo-factor`, `POST /auth/cerrar-sesion`, `GET /auth/sesion`, `POST /cuenta/segundo-factor` y `POST /cuenta/segundo-factor/confirmar`. Cubre: FR-018, FR-021, FR-022, FR-023, FR-043, SC-005. Archivos: `src/MesaPartes.Application/Autenticacion/`, `src/MesaPartes.Application/Cuenta/SegundoFactor.cs`, `src/MesaPartes.Api/Controladores/AutenticacionController.cs`, `src/MesaPartes.Api/Controladores/CuentaController.cs`. Depende de T035, T043, T055, T059, T061 y T062.

### Núcleo de invitaciones

- [ ] T064 [P] Escribir las pruebas del núcleo de invitaciones (deben fallar hasta T065): consulta con el token en el cuerpo, envío de códigos de correo y SMS tras informar DNI y celular, activación de una persona sin cuenta (contraseña, verificación de ambos canales y segundo factor obligatorio), vigencia de 72 horas, un solo uso, DNI duplicado, límites de solicitudes y la restricción de datos que impide dejar menos de dos superadministradores activos. Cubre: FR-001, FR-009, FR-013, FR-028, FR-044. Archivos: `tests/MesaPartes.Api.IntegrationTests/Invitaciones/InvitacionesNucleoTests.cs`, `tests/MesaPartes.Api.IntegrationTests/Invitaciones/MinimoDeSuperadministradoresTests.cs`. Depende de T012.
- [ ] T065 Implementar el núcleo de invitaciones para cuentas nuevas: servicio de invitaciones, `POST /invitaciones/consultar`, `POST /invitaciones/codigos` y `POST /invitaciones/activar` (la ruta de cuenta existente la agrega T123); el comando de configuración inicial de un solo uso (no un endpoint) que crea las invitaciones de los dos superadministradores iniciales desde `Plataforma:SuperadministradoresIniciales`, falla si ya existen y queda documentado en `quickstart.md` (R-19); y la restricción de datos (disparador) que impide dejar menos de dos superadministradores activos. Cubre: FR-001, FR-028, FR-044. Archivos: `src/MesaPartes.Application/Administracion/Invitaciones.cs`, `src/MesaPartes.Api/Controladores/InvitacionesController.cs`, `src/MesaPartes.Api/ArranqueDePlataforma.cs`, `src/MesaPartes.Infrastructure/Persistencia/Scripts/minimo_superadministradores.sql`. Depende de T037, T038, T055, T061, T063 y T064.

### API base

- [ ] T066 Implementar la configuración común de la API con sus pruebas: errores RFC 9457 con el campo `codigo`, integración de FluentValidation, políticas de limitación de solicitudes (nativa más contadores en base de datos para los límites críticos, `429` con `Retry-After`), y la redacción de datos personales, cookies y encabezados de autorización en registros y trazas. Cubre: FR-035, RNF-12, R-11, R-20. Archivos: `src/MesaPartes.Api/Middleware/ManejoDeErroresMiddleware.cs`, `src/MesaPartes.Api/Configuracion/LimitacionConfiguracion.cs`, `src/MesaPartes.Infrastructure/Cache/ContadoresDeLimite.cs`, `src/MesaPartes.ServiceDefaults/Redaccion.cs`, `tests/MesaPartes.Api.IntegrationTests/Api/ErroresYRegistrosTests.cs`. Depende de T030 y T055.
- [ ] T067 [P] Escribir la prueba de conformidad con el contrato: compara las rutas, métodos y esquemas expuestos por la API con `contracts/openapi.yaml` y falla si una ruta incluye datos personales o tokens. Cubre: RNF-12, FR-035. Archivos: `tests/MesaPartes.Api.IntegrationTests/Api/ConformidadConContratoTests.cs`. Depende de T012.
- [ ] T068 [P] Configurar en `ServiceDefaults`, sobre el esqueleto de T010, solo la redacción y los atributos de observabilidad: atributos de institución por identificador y filtros que impiden registrar cuerpos de solicitudes. Cubre: RNF-12, R-20. Archivos: `src/MesaPartes.ServiceDefaults/Extensions.cs`, `src/MesaPartes.Api/Program.cs`. Depende de T010.

### Frontend base

- [ ] T069 Configurar el cliente de la API generado desde `contracts/openapi.yaml` (comando de generación en `package.json`), TanStack Query y el manejo de errores por `codigo` con mensajes en español. Cubre: RNF-12, principio VII. Archivos: `web/src/api/`, `web/package.json`. Depende de T015.
- [ ] T070 Implementar el router por áreas (administrado, institución y plataforma), el contexto de institución que lee `GET /institucion/actual` y aplica el acento institucional como variable CSS, los diseños de celular y de escritorio y el ayudante de tokens en el fragmento de la URL (lee, envía en el cuerpo, borra con `history.replaceState` y no guarda), con pruebas con Vitest. Cubre: FR-004, RNF-14, RNF-12. Archivos: `web/src/rutas/`, `web/src/areas/comun/ContextoDeInstitucion.tsx`, `web/src/api/tokenEnFragmento.ts`, `web/src/api/tokenEnFragmento.test.ts`. Depende de T016 y T069.
- [ ] T071 [P] Implementar los componentes comunes según los prototipos: sello, filete, campo de formulario accesible con etiqueta y error asociados, botón, tarjeta, encabezado institucional, navegación inferior y estados vacíos, con pruebas de componentes. Cubre: RNF-14, principio VII. Archivos: `web/src/componentes/`. Depende de T016.
- [ ] T072 [MANUAL] Revisar y aprobar los prototipos de las pantallas que faltan en el lienzo aprobado (hoy solo hay 14). Cubre: RNF-14, principio VII.
  1. Revisar esta lista de pantallas sin prototipo en el alcance de la entrega: (a) configuración del segundo factor con código QR y códigos de recuperación; (b) activación de una invitación (persona nueva y persona con cuenta existente que debe iniciar sesión); (c) crear la contraseña nueva con el enlace de recuperación; (d) cambio de contraseña desde *Mi cuenta*; (e) restablecimiento del segundo factor del administrador de una institución por el superadministrador; (f) formularios de áreas, de invitar personal, de horario y de días inhábiles, la acción de restablecer el segundo factor del personal y la lista de auditoría.
  2. Pedirme que prepare las propuestas en el lienzo con el mismo estilo (RNF-14), o aportar tus propios diseños.
  3. Revisarlas en el lienzo y aprobarlas o pedir cambios. Sin esta aprobación no se implementan las pantallas de la lista (T073, T087, T115, T116 y T126). Las pantallas de lo diferido (recuperación por autoservicio, cambio de contacto, identidad visual del administrador, corrección de subdominio y gestión de superadministradores) no se diseñan en esta entrega.
- [ ] T073 Implementar las pantallas 5 (inicio de sesión) y 6 (verificación en dos pasos) del prototipo y la pantalla de configuración del segundo factor con código QR y códigos de recuperación (diseño aprobado en T072), conectadas a los endpoints de T063. En la pantalla 6, el enlace "Perdí mi aplicación y mis códigos" y su texto de 24 horas se reemplazan por el enlace "Solicite el restablecimiento a su institución" (la recuperación por autoservicio está diferida, FR-023). Cubre: FR-018, FR-021, FR-022, FR-023, FR-043. Archivos: `web/src/areas/comun/acceso/`. Depende de T063, T070, T071 y T072.

**Punto de control**: la base está lista. Se puede iniciar sesión (con segundo factor), la institución se resuelve por subdominio, los datos están cifrados y aislados, y los mensajes pasan por la bandeja de salida. Las historias pueden comenzar.

---

## Fase 4: Historia de usuario 1 — Instituciones y resolución por subdominio (Prioridad: P1) 🎯 MVP

**Objetivo**: el superadministrador registra, edita, desactiva y reactiva instituciones; cada subdominio muestra solo su identidad; los subdominios inexistentes o desactivados se tratan sin filtrar datos; el primer administrador recibe su invitación sin que el superadministrador conozca su DNI ni su celular.

**Prueba independiente**: con un superadministrador autenticado, registrar una institución, abrir su subdominio, desactivarla y reactivarla, y activar la invitación de su administrador (quickstart E1 y E5).

### Pruebas de la historia 1 (deben fallar antes de implementar)

- [ ] T074 [P] [US1] Pruebas unitarias del dominio: formato y nombres reservados del subdominio (www, api, admin, app, mail, static, status), contraste mínimo de 4,5:1 del color contra el pergamino, estados de la institución y validación de logotipo (firma de archivo, tamaño de 1 MB, saneado de SVG). Cubre: FR-002, FR-006. Archivos: `tests/MesaPartes.Domain.Tests/Instituciones/SubdominioTests.cs`, `tests/MesaPartes.Domain.Tests/Instituciones/ColorInstitucionalTests.cs`, `tests/MesaPartes.Domain.Tests/Instituciones/LogotipoTests.cs`. Depende de T028.
- [ ] T075 [P] [US1] Pruebas de integración de los escenarios 1 a 7: registro y edición de una institución, subdominio repetido y reservado, comprobación de disponibilidad, color con contraste insuficiente, identidad por subdominio (`200`), subdominio inexistente (`404`), institución desactivada (`403`, sin iniciar sesión ni registrarse), revocación de sesiones al desactivar y reactivación con datos intactos. Cubre: FR-001 a FR-006, SC-008. Archivos: `tests/MesaPartes.Api.IntegrationTests/Instituciones/RegistroDeInstitucionTests.cs`, `tests/MesaPartes.Api.IntegrationTests/Instituciones/ResolucionPorSubdominioTests.cs`. Depende de T012 y T063.
- [ ] T076 [P] [US1] Prueba de integración del escenario 9: primer administrador con solo nombres y correo, invitación enviada, activación con DNI y celular verificados y superadministrador sin acceso a esos datos. Cubre: FR-001, FR-026. Archivos: `tests/MesaPartes.Api.IntegrationTests/Instituciones/PrimerAdministradorTests.cs`. Depende de T012 y T065.

### Implementación de la historia 1

- [ ] T077 [P] [US1] Implementar el dominio de instituciones: `Institucion`, `Subdominio` con formato y nombres reservados, `ColorInstitucional` con el cálculo de contraste de WCAG y reglas de `Logotipo`. Cubre: FR-001, FR-002, FR-003, FR-006. Archivos: `src/MesaPartes.Domain/Instituciones/Institucion.cs`, `src/MesaPartes.Domain/Instituciones/Subdominio.cs`, `src/MesaPartes.Domain/Instituciones/ColorInstitucional.cs`, `src/MesaPartes.Domain/Instituciones/Logotipo.cs`. Depende de T074.
- [ ] T078 [APROBACIÓN] [US1] Instalar el SDK de AWS S3 para .NET (acceso a Cloudflare R2) y decidir cómo se sanea el SVG (analizador propio con lista blanca sobre `System.Xml` frente a una biblioteca) y cómo se leen las dimensiones del PNG, evitando bibliotecas con licencia comercial. Cubre: FR-006. Archivos: `Directory.Packages.props`, `docs/licencias.md`. Depende de T025.
- [ ] T079 [US1] Implementar los casos de uso de plataforma: registrar institución (con la designación del primer administrador), editar nombre, tipo, logotipo y color, desactivar y reactivar (revoca sesiones e invalida la caché), comprobar disponibilidad del subdominio, listar y obtener la identidad actual, con auditoría. Cubre: FR-001, FR-003, FR-004, FR-005, FR-036. Archivos: `src/MesaPartes.Application/Instituciones/`. Depende de T049, T056, T061, T065, T075 y T077.
- [ ] T080 [US1] Crear la función `SECURITY DEFINER` `invitar_primer_administrador` y las políticas de RLS del contexto de plataforma sobre `instituciones`, de modo que el superadministrador no lea tablas de institución; añadir la migración y las pruebas de RLS correspondientes. Cubre: FR-001, FR-026, RNF-13. Archivos: `src/MesaPartes.Infrastructure/Persistencia/Scripts/invitar_primer_administrador.sql`, `src/MesaPartes.Infrastructure/Persistencia/Migraciones/`, `tests/MesaPartes.Api.IntegrationTests/Aislamiento/ContextoPlataformaTests.cs`. Depende de T038 y T076.
- [ ] T081 [P] [US1] Implementar el almacén de logotipos: puerto `IAlmacenDeLogotipos`, adaptador de R2 con claves por hash del contenido, validación de PNG y SVG saneado de hasta 1 MB, limpieza diferida del logotipo anterior y adaptador falso para pruebas. Cubre: FR-001, FR-003, FR-006. Archivos: `src/MesaPartes.Application/Puertos/IAlmacenDeLogotipos.cs`, `src/MesaPartes.Infrastructure/Almacenamiento/AlmacenDeLogotipos.cs`, `src/MesaPartes.Infrastructure/Almacenamiento/SaneadorDeSvg.cs`, `src/MesaPartes.Infrastructure/Almacenamiento/Falso/`. Depende de T074 y T078.
- [ ] T082 [US1] Implementar los controladores: `GET /institucion/actual`, `/plataforma/instituciones` (registro, lista, detalle, edición, desactivar y reactivar), `POST /plataforma/instituciones/buscar` (término y página en el cuerpo), `/plataforma/subdominios/disponibilidad` y `PUT /plataforma/instituciones/{id}/logotipo`; las pruebas de T075 y T076 y la conformidad del contrato deben pasar. Cubre: FR-001 a FR-006. Archivos: `src/MesaPartes.Api/Controladores/InstitucionesController.cs`, `src/MesaPartes.Api/Controladores/PlataformaInstitucionesController.cs`. Depende de T067, T079, T080 y T081.
- [ ] T083 [APROBACIÓN] [US1] Instalar Wrangler y las herramientas de prueba del Worker de Cloudflare. Cubre: R-01. Archivos: `web/worker/package.json`. Depende de T015.
- [ ] T084 [US1] Implementar el Worker de Cloudflare: servir la aplicación y los activos, enrutar `/api/*` al backend inyectando `X-Forwarded-Host`, el secreto de origen y `CF-Connecting-IP`, y agregar `Referrer-Policy: no-referrer` y la política de seguridad de contenido con `img-src` limitado al propio origen y a `static.mesadepartesvirtual.win`; con pruebas locales (sin redirecciones, FR-042 diferido). Cubre: FR-004, FR-005, RNF-12. Archivos: `web/worker/src/index.ts`, `web/worker/wrangler.toml`, `web/worker/pruebas/`. Depende de T032 y T083.
- [ ] T085 [P] [US1] Implementar las pantallas 9 (portada de la institución) y 12 (institución no encontrada o no disponible) del prototipo, ocultando los elementos fuera del módulo (trámites, expedientes y asistente virtual). Cubre: FR-004, FR-005. Archivos: `web/src/areas/comun/portada/`, `web/src/areas/comun/error/`. Depende de T071 y T082.
- [ ] T086 [P] [US1] Implementar las pantallas 8 (registrar institución con vista previa, disponibilidad del subdominio y subida del logotipo) y 14 (lista de instituciones con las acciones disponibles: editar nombre, tipo, logotipo y color, desactivar, reactivar y restablecer el segundo factor del administrador) del prototipo, sin la corrección de subdominio. Cubre: FR-001, FR-002, FR-003, FR-006. Archivos: `web/src/areas/plataforma/instituciones/`. Depende de T071 y T082.
- [ ] T087 [P] [US1] Implementar la pantalla de activación de una invitación para una persona sin cuenta (lee el token del fragmento, pide DNI y celular, códigos de ambos canales y contraseña, y lleva a configurar el segundo factor), con el diseño aprobado en T072. Cubre: FR-001, FR-009, FR-013, FR-028. Archivos: `web/src/areas/comun/invitacion/`. Depende de T065, T070, T071 y T072.
- [ ] T088 [MANUAL] [US1] Configurar Cloudflare (dominio, DNS, R2 y Worker). Cubre: R-01, R-09, R-17.
  1. Entrar en el panel de Cloudflare, agregar el dominio `mesadepartesvirtual.win` y cambiar los servidores de nombres en el registrador por los que indique Cloudflare.
  2. En *DNS*, crear un registro comodín `*` con proxy activado (por ejemplo un registro `AAAA` con valor `100::`); así el Worker atiende todos los subdominios, incluidos `admin` y los de cada institución.
  3. En *SSL/TLS*, elegir el modo *Full (strict)*; el certificado universal cubre un nivel de subdominios.
  4. En *R2*, crear el bucket privado `mpv-logotipos`; crear un token de API de R2 con permisos de lectura y escritura solo sobre ese bucket y anotar el identificador de cuenta, la clave de acceso, la clave secreta y el *endpoint* compatible con S3.
  5. En el bucket, agregar el dominio personalizado `static.mesadepartesvirtual.win` en modo de solo lectura y confirmar el encabezado de caché de los objetos.
  6. Guardar las credenciales de R2 en los secretos locales (y en Key Vault al desplegar, T138).
  7. Con Wrangler (T083), iniciar sesión con `wrangler login`, desplegar el Worker de T084, crear la ruta `*.mesadepartesvirtual.win/*` y registrar el secreto `ORIGIN_SECRET` con `wrangler secret put` (el mismo valor que `Worker:SecretoOrigen`). La variable `BACKEND_URL` se completa cuando exista el backend (T138).
  8. Avisar cuando esté hecho.
- [ ] T089 [US1] Verificar la historia 1: ejecutar las pruebas de T074 a T076 y de conformidad con el contrato, recorrer los escenarios E1 y E5 de `quickstart.md` y actualizar sus comandos reales. Cubre: FR-001 a FR-006. Archivos: `specs/001-instituciones-auth-casilla/quickstart.md`. Depende de T082, T084 a T087.

**Punto de control**: la historia 1 es funcional y probada de forma independiente.

---

## Fase 5: Historia de usuario 2 — Registro del administrado y casilla electrónica (Prioridad: P1)

**Objetivo**: una persona mayor de edad se registra en una institución con tres aceptaciones, verifica correo y celular en una misma pantalla y obtiene su casilla única y vacía.

**Prueba independiente**: completar el registro en una institución, ver la casilla vacía, repetir el DNI en la misma institución (rechazado) y registrarlo en otra (aceptado) (quickstart E2 y E3).

### Pruebas de la historia 2 (deben fallar antes de implementar)

- [ ] T090 [P] [US2] Pruebas unitarias del registro: formato de DNI, correo y celular peruano, política de contraseña, exigencia de las tres aceptaciones, vigencia de 1 hora del registro pendiente y unicidad por institución. Cubre: FR-007, FR-008, FR-012, FR-015, FR-039. Archivos: `tests/MesaPartes.Application.Tests/Registro/ReglasDeRegistroTests.cs`. Depende de T028.
- [ ] T091 [P] [US2] Pruebas de integración de los escenarios 1, 2, 3 y 6: envío de códigos a correo y SMS, verificación en una sola solicitud, rechazo sin una aceptación, códigos vencidos o incorrectos con reenvío por canal sin repetir datos. Cubre: FR-007, FR-009, FR-012, FR-013, FR-015. Archivos: `tests/MesaPartes.Api.IntegrationTests/Registro/RegistroDeAdministradoTests.cs`. Depende de T012 y T065.
- [ ] T092 [P] [US2] Pruebas de integración de los escenarios 4, 5, 7 y 8: DNI repetido en la institución, mismo DNI en otra institución con casilla propia, correo repetido con otro DNI, envío doble simultáneo con una sola cuenta y una sola casilla, y casilla con bandeja vacía. Cubre: FR-010, FR-011, FR-014, FR-016, FR-017, FR-038, SC-004. Archivos: `tests/MesaPartes.Api.IntegrationTests/Registro/UnicidadYCasillaTests.cs`. Depende de T012 y T065.

### Implementación de la historia 2

- [ ] T093 [P] [US2] Implementar el dominio del registro: `Casilla`, `Aceptacion`, `RegistroPendiente` y las reglas de mayoría de edad declarada, unicidad y vigencia. Cubre: FR-010, FR-014, FR-015, FR-039. Archivos: `src/MesaPartes.Domain/Identidad/Casilla.cs`, `src/MesaPartes.Domain/Identidad/Aceptacion.cs`, `src/MesaPartes.Domain/Identidad/RegistroPendiente.cs`. Depende de T090.
- [ ] T094 [P] [US2] Configurar en EF Core las entidades `casillas`, `aceptaciones` y `registros_pendientes` según `data-model.md` (`casillas.usuario_id`, `casillas.estado`, `casillas.activada_en`, `aceptaciones.texto_legal_id`, `aceptaciones.aceptada_en`, `registros_pendientes.dni_idx`, `registros_pendientes.correo_idx`, `registros_pendientes.datos`, `registros_pendientes.expira_en`) con su migración y RLS. Cubre: FR-007, FR-014, FR-015. Archivos: `src/MesaPartes.Infrastructure/Persistencia/Configuraciones/CasillaConfiguracion.cs`, `src/MesaPartes.Infrastructure/Persistencia/Configuraciones/AceptacionConfiguracion.cs`, `src/MesaPartes.Infrastructure/Persistencia/Configuraciones/RegistroPendienteConfiguracion.cs`, `src/MesaPartes.Infrastructure/Persistencia/Migraciones/`. Depende de T038 y T093.
- [ ] T095 [US2] Implementar los casos de uso `IniciarRegistro`, `VerificarRegistro` (una transacción que crea la cuenta, la casilla y las aceptaciones, y abre la sesión) y `ReenviarCodigo`, con la siembra provisional de los tres textos legales, y auditoría. Cubre: FR-007 a FR-017, FR-038, FR-039. Archivos: `src/MesaPartes.Application/Registro/`, `src/MesaPartes.Application/Casilla/`, `src/MesaPartes.Infrastructure/Persistencia/Semillas/TextosLegalesIniciales.cs`. Depende de T055, T063, T091, T092, T093 y T094.
- [ ] T096 [MANUAL] [US2] Redactar y aprobar los textos legales definitivos. Cubre: FR-015, principio I.
  1. Redactar los tres textos: términos de notificación electrónica (Ley 31736), tratamiento de datos personales (Ley 29733) y declaración jurada de veracidad de datos y mayoría de edad.
  2. Pedir una revisión de asesoría legal sobre el contenido y los plazos de conservación provisionales de `research.md` R-21.
  3. Guardar la versión 1 de cada texto en `docs/legal/` en archivos de texto, con título y contenido.
  4. Avisar para reemplazar la siembra provisional de T095 por los textos definitivos. Sin este paso no se puede publicar el registro en producción.
- [ ] T097 [US2] Implementar los controladores `GET /textos-legales`, `POST /registro`, `POST /registro/{registroId}/verificar`, `POST /registro/{registroId}/reenviar` y `GET /casilla`, y el trabajo de Hangfire que elimina registros pendientes y códigos vencidos. Cubre: FR-007 a FR-017. Archivos: `src/MesaPartes.Api/Controladores/RegistroController.cs`, `src/MesaPartes.Api/Controladores/CasillaController.cs`, `src/MesaPartes.Infrastructure/TareasEnSegundoPlano/LimpiezaDeRegistrosJob.cs`. Depende de T067 y T095.
- [ ] T098 [P] [US2] Implementar las pantallas 1, 2, 3 y 4 del prototipo (registro en 3 pasos, aceptaciones y contraseña, verificación de correo y celular en una pantalla, casilla vacía), ocultando la pestaña de trámites y los accesos fuera del módulo. Cubre: FR-007 a FR-017, FR-037. Archivos: `web/src/areas/administrado/registro/`, `web/src/areas/administrado/casilla/`. Depende de T071 y T097.
- [ ] T099 [APROBACIÓN] [US2] Instalar los SDK o clientes de los proveedores reales: Twilio (SMS) y Azure Communication Services Email (correo). Cubre: R-08. Archivos: `Directory.Packages.props`. Depende de T050.
- [ ] T100 [MANUAL] [US2] Crear y configurar la cuenta de Twilio. Cubre: FR-013, R-08.
  1. Entrar en twilio.com, crear la cuenta, verificar el correo y el teléfono, y cargar saldo.
  2. Revisar la guía de Twilio para SMS en Perú: remitente alfanumérico y requisitos de registro, y las tarifas por mensaje; anotar el costo estimado.
  3. En *Messaging → Settings → Geo permissions*, habilitar Perú.
  4. Crear un *Messaging Service* y asociarle el remitente (alfanumérico o número) disponible para Perú; anotar su identificador.
  5. Crear una clave de API (API Key y Secret) para la aplicación y anotar el *Account SID*.
  6. Guardar las credenciales en secretos locales y, al desplegar, en Key Vault. Avisar cuando esté hecho.
- [ ] T101 [MANUAL] [US2] Crear y configurar Azure Communication Services Email. Cubre: FR-009, R-08.
  1. En el portal de Azure, crear un recurso *Communication Services* y un recurso *Email Communication Services* en el grupo `rg-mesapartes`.
  2. Para pruebas, agregar el dominio administrado por Azure; para producción, agregar el dominio personalizado `mesadepartesvirtual.win` y crear en Cloudflare los registros DNS (SPF, DKIM y los de verificación) que indica Azure.
  3. Esperar la verificación del dominio y conectarlo al recurso de Communication Services.
  4. Crear una dirección de remitente (por ejemplo `no-responder`).
  5. Copiar la cadena de conexión y guardarla en secretos locales y, al desplegar, en Key Vault. Avisar cuando esté hecho.
- [ ] T102 [P] [US2] Implementar los adaptadores reales de SMS (Twilio) y de correo (Azure Communication Services) con `Microsoft.Extensions.Http.Resilience`, la selección por entorno y pruebas con un doble HTTP. Cubre: FR-009, FR-013, R-08. Archivos: `src/MesaPartes.Infrastructure/Mensajeria/Twilio/EnviadorDeSmsTwilio.cs`, `src/MesaPartes.Infrastructure/Mensajeria/Azure/EnviadorDeCorreoAzure.cs`, `tests/MesaPartes.Application.Tests/Mensajeria/AdaptadoresRealesTests.cs`. Depende de T052, T099, T100 y T101.
- [ ] T103 [US2] Verificar la historia 2: ejecutar las pruebas de T090 a T092, recorrer los escenarios E2 y E3 de `quickstart.md` y actualizar sus comandos reales. Cubre: FR-007 a FR-017, FR-038, FR-039. Archivos: `specs/001-instituciones-auth-casilla/quickstart.md`. Depende de T097, T098 y T102.

**Punto de control**: las historias 1 y 2 funcionan de forma independiente.

---

## Fase 6: Historia de usuario 3 — Aislamiento total entre instituciones (Prioridad: P1)

**Objetivo**: ninguna persona de una institución puede ver ni modificar datos de otra, ni por la interfaz, ni manipulando solicitudes, ni por la base de datos.

**Prueba independiente**: con dos instituciones con datos de prueba, todos los intentos de acceso cruzado son rechazados o no devuelven datos (quickstart E4).

- [ ] T104 [US3] Pruebas de integración de los escenarios 1, 3 y 4: una matriz parametrizada que recorre todos los endpoints del contrato con identificadores de otra institución y con listados y búsquedas, y exige rechazo o cero resultados sin revelar si el dato existe; la matriz se genera desde `contracts/openapi.yaml` para cubrir los endpoints que se agreguen. Cubre: FR-033, RNF-13. Archivos: `tests/MesaPartes.Api.IntegrationTests/Aislamiento/MatrizEntreInstitucionesTests.cs`. Depende de T067, T082 y T097.
- [ ] T105 [P] [US3] Pruebas del escenario 2 y de base de datos con todas las entidades: una sesión de la institución A no autentica en B, la cookie `__Host-` no tiene atributo `Domain`, el superadministrador no inicia sesión desde un subdominio de institución, SQL directo con el rol de la aplicación, variable ausente, consulta con `IgnoreQueryFilters`, contexto de plataforma sin acceso a tablas de institución y reinicio de variables en el grupo de conexiones. Cubre: FR-018, FR-033, FR-043, RNF-13. Archivos: `tests/MesaPartes.Api.IntegrationTests/Aislamiento/SesionEntreSubdominiosTests.cs`, `tests/MesaPartes.Api.IntegrationTests/Aislamiento/RlsCompletoTests.cs`. Depende de T061, T080, T082 y T094.
- [ ] T106 [US3] Corregir las brechas que revelen T104 y T105 (filtros, políticas, respuestas que filtran existencia) y endurecer las reglas de NetArchTest para que toda entidad con `institucion_id` tenga filtro y política RLS. Cubre: FR-033, RNF-13, principio II. Archivos: `src/MesaPartes.Infrastructure/Persistencia/`, `src/MesaPartes.Api/Controladores/`, `tests/MesaPartes.Architecture.Tests/ReglasDeAislamientoTests.cs`. Depende de T104 y T105.
- [ ] T107 [US3] Verificar la historia 3: todas las pruebas de aislamiento en verde y recorrido de E4 de `quickstart.md`. Cubre: FR-033, RNF-13. Archivos: `specs/001-instituciones-auth-casilla/quickstart.md`. Depende de T106.

**Punto de control**: las tres historias P1 son funcionales y están probadas. **Alcance mínimo recomendado (MVP)**: fases 1 a 6.

---

## Fase 7: Historia de usuario 4 — Acceso seguro (Prioridad: P2)

**Objetivo**: bloqueo por intentos fallidos, recuperación y cambio de contraseña, segundo factor opcional u obligatorio con códigos de recuperación, restablecimientos del segundo factor (del personal y de los administrados, ante su solicitud, por el administrador de la institución; y del administrador de la institución por el superadministrador) y acceso del superadministrador solo desde la plataforma. Quedan diferidos la recuperación por autoservicio con espera de 24 horas, el cambio de correo o celular y la gestión de superadministradores.

**Prueba independiente**: iniciar sesión, recuperar y cambiar una contraseña, activar el segundo factor y restablecerlo por el administrador de la institución y por el superadministrador (quickstart E7, E8 y E10).

### Pruebas de la historia 4 (deben fallar antes de implementar)

- [ ] T108 [P] [US4] Pruebas unitarias: bloqueo tras 5 intentos durante 15 minutos, vigencia del enlace de recuperación (30 minutos), uso único de códigos de recuperación y obligatoriedad del segundo factor para el personal y el superadministrador. Cubre: FR-019, FR-020, FR-022, FR-023, FR-043. Archivos: `tests/MesaPartes.Application.Tests/Autenticacion/`. Depende de T028.
- [ ] T109 [P] [US4] Pruebas de integración de los escenarios 1, 2, 3, 6, 17 y 18: inicio de sesión, bloqueo, recuperación de contraseña con respuesta idéntica exista o no el correo, cambio de contraseña con cierre de las demás sesiones y aviso por correo, rechazo con datos incorrectos y `GET /cuenta` (identidad y contacto enmascarados, estado del segundo factor y roles). Cubre: FR-018, FR-019, FR-020, FR-045. Archivos: `tests/MesaPartes.Api.IntegrationTests/Autenticacion/ContrasenasTests.cs`. Depende de T012 y T063.
- [ ] T110 [P] [US4] Pruebas de integración de los escenarios 4, 5, 7, 8, 9, 14 y 16: activar y desactivar el segundo factor, obligatoriedad para el personal, uso de un código de recuperación, restablecimiento por el administrador de la institución (del personal y de un administrado que lo solicita, con referencia y auditoría) y por el superadministrador (sin acceso a datos de la institución), y acceso del superadministrador solo desde `admin` con segundo factor (la restricción de dos superadministradores como mínimo se prueba solo en T064). Cubre: FR-021, FR-022, FR-023, FR-040, FR-043, SC-005. Archivos: `tests/MesaPartes.Api.IntegrationTests/Autenticacion/SegundoFactorTests.cs`, `tests/MesaPartes.Api.IntegrationTests/Autenticacion/RestablecimientosTests.cs`. Depende de T012 y T063.

### Implementación de la historia 4

- [ ] T111 [US4] Completar el inicio de sesión con el bloqueo temporal por intentos fallidos y la respuesta genérica, con auditoría. Cubre: FR-018, FR-020. Archivos: `src/MesaPartes.Application/Autenticacion/IniciarSesion.cs`. Depende de T108 y T109.
- [ ] T112 [US4] Implementar la recuperación de contraseña (`POST /auth/contrasena/olvide` y `POST /auth/contrasena/restablecer` con el token en el cuerpo) el cambio de contraseña (`PUT /cuenta/contrasena`) con revocación de las demás sesiones y aviso por correo, y `GET /cuenta` (identidad y contacto enmascarados, estado del segundo factor y roles, para la pantalla 11). Cubre: FR-019, FR-045. Archivos: `src/MesaPartes.Application/Autenticacion/RecuperarContrasena.cs`, `src/MesaPartes.Application/Cuenta/CambiarContrasena.cs`, `src/MesaPartes.Api/Controladores/AutenticacionController.cs`, `src/MesaPartes.Api/Controladores/CuentaController.cs`. Depende de T109 y T111.
- [ ] T113 [US4] Implementar el segundo factor opcional y obligatorio: activar, desactivar (no permitido para personal ni superadministradores), uso de un código de recuperación (`POST /auth/segundo-factor/recuperacion`) y obligatoriedad de la cuenta con perfil de personal. Cubre: FR-021, FR-022, FR-023. Archivos: `src/MesaPartes.Application/Cuenta/SegundoFactor.cs`, `src/MesaPartes.Api/Controladores/AutenticacionController.cs`, `src/MesaPartes.Api/Controladores/CuentaController.cs`. Depende de T110 y T111.
- [ ] T114 [US4] Implementar los restablecimientos del segundo factor: `POST /admin/personal/{usuarioId}/restablecer-segundo-factor` (aplica al personal y a un administrado que lo solicita, con su referencia obligatoria y la auditoría; no aplica al administrador de la institución) y, para el administrador de la institución, la función `SECURITY DEFINER` `restablecer_segundo_factor_de_administrador` con su endpoint de plataforma `POST /plataforma/instituciones/{id}/administrador/restablecer-segundo-factor`, que exige la referencia de la solicitud y la auditoría; y reforzar que el superadministrador solo inicia sesión desde `admin` con segundo factor. Cubre: FR-023, FR-040, FR-043. Archivos: `src/MesaPartes.Infrastructure/Persistencia/Scripts/restablecer_segundo_factor_de_administrador.sql`, `src/MesaPartes.Application/Administracion/RestablecerSegundoFactor.cs`, `src/MesaPartes.Api/Controladores/AdministracionPersonalController.cs`, `src/MesaPartes.Api/Controladores/PlataformaInstitucionesController.cs`. Depende de T110 y T113.
- [ ] T115 [P] [US4] Implementar la pantalla 10 (olvidé mi contraseña), la de crear la contraseña nueva con el enlace y la 11 (mi cuenta, con cambio de contraseña y activación del segundo factor, y los datos de identidad y de contacto solo de lectura), con los diseños aprobados en T072. Cubre: FR-019, FR-021, FR-045. Archivos: `web/src/areas/administrado/cuenta/`, `web/src/areas/comun/recuperacion/`. Depende de T071, T072 y T112.
- [ ] T116 [P] [US4] Implementar la acción de la plataforma para restablecer el segundo factor del administrador de una institución con la referencia de la solicitud, dentro de la pantalla 14, con el diseño aprobado en T072. Cubre: FR-040. Archivos: `web/src/areas/plataforma/instituciones/RestablecerSegundoFactor.tsx`. Depende de T071, T072 y T114.
- [ ] T117 [US4] Verificar la historia 4: ejecutar las pruebas de T108 a T110, recorrer los escenarios E7, E8 y E10 de `quickstart.md` y actualizar sus comandos reales. Cubre: FR-018 a FR-023, FR-040, FR-043 a FR-045. Archivos: `specs/001-instituciones-auth-casilla/quickstart.md`. Depende de T112 a T116.

**Punto de control**: las historias 1 a 4 funcionan.

---

## Fase 8: Historia de usuario 5 — Configuración institucional (Prioridad: P2)

**Objetivo**: el administrador de la institución gestiona áreas, personal (con invitaciones, también para cuentas existentes), horario y días inhábiles y consulta la auditoría. Quedan diferidas la corrección de DNI y nombres y la identidad visual editable por el administrador.

**Prueba independiente**: un administrador de la institución crea un área, invita a un responsable, define el horario y registra un día inhábil (quickstart E9).

### Pruebas de la historia 5 (deben fallar antes de implementar)

- [ ] T118 [P] [US5] Pruebas unitarias: tramos de horario sin solapamiento y con cierre posterior a la apertura, días inhábiles de fecha pasada con el reloj simulado en `America/Lima`, y reglas de rol y área. Cubre: FR-027, FR-030, FR-031. Archivos: `tests/MesaPartes.Domain.Tests/Configuracion/HorarioTests.cs`, `tests/MesaPartes.Domain.Tests/Configuracion/DiaInhabilTests.cs`. Depende de T028.
- [ ] T119 [P] [US5] Pruebas de integración de los escenarios 1, 2, 5, 6, 10 y 11: crear áreas, invitar al personal, baja con revocación de sesiones, rechazo por falta de permisos y activación de una invitación para una cuenta existente (con sesión de esa cuenta y correo coincidente) y su rechazo sin sesión, con sesión de otra cuenta o con correo distinto; y la búsqueda de administrados por DNI en el cuerpo (solo el administrador de la institución, con límite de solicitudes y auditoría) para restablecerles el segundo factor. Cubre: FR-023, FR-027, FR-028, FR-029, FR-048. Archivos: `tests/MesaPartes.Api.IntegrationTests/Administracion/AreasYPersonalTests.cs`, `tests/MesaPartes.Api.IntegrationTests/Invitaciones/ActivacionConCuentaExistenteTests.cs`. Depende de T012 y T065.
- [ ] T120 [P] [US5] Pruebas de integración de los escenarios 3, 4 y 7 y de la lista de auditoría: horario, días inhábiles (fecha pasada rechazada) y consulta de la auditoría de la institución. Cubre: FR-030, FR-031, FR-036. Archivos: `tests/MesaPartes.Api.IntegrationTests/Administracion/HorarioYDiasTests.cs`, `tests/MesaPartes.Api.IntegrationTests/Administracion/AuditoriaListaTests.cs`. Depende de T012 y T082.

### Implementación de la historia 5

- [ ] T121 [P] [US5] Implementar el dominio de configuración: `Area`, `PerfilPersonal` con rol y estado, `HorarioDeAtencion` por tramos y `DiaInhabil`. Cubre: FR-027, FR-028, FR-030, FR-031. Archivos: `src/MesaPartes.Domain/Configuracion/Area.cs`, `src/MesaPartes.Domain/Identidad/PerfilPersonal.cs`, `src/MesaPartes.Domain/Configuracion/HorarioDeAtencion.cs`, `src/MesaPartes.Domain/Configuracion/DiaInhabil.cs`. Depende de T118.
- [ ] T122 [P] [US5] Configurar en EF Core las entidades `areas`, `perfiles_personal`, `horarios_tramos` y `dias_inhabiles` según `data-model.md` (`areas.nombre`, `areas.activa`, `perfiles_personal.usuario_id`, `perfiles_personal.rol`, `perfiles_personal.area_id`, `perfiles_personal.estado`, `horarios_tramos.dia_semana`, `horarios_tramos.hora_apertura`, `horarios_tramos.hora_cierre`, `dias_inhabiles.fecha`, `dias_inhabiles.motivo`), con su migración y RLS. Cubre: FR-027 a FR-031. Archivos: `src/MesaPartes.Infrastructure/Persistencia/Configuraciones/AreaConfiguracion.cs`, `src/MesaPartes.Infrastructure/Persistencia/Configuraciones/PerfilPersonalConfiguracion.cs`, `src/MesaPartes.Infrastructure/Persistencia/Configuraciones/HorarioConfiguracion.cs`, `src/MesaPartes.Infrastructure/Persistencia/Configuraciones/DiaInhabilConfiguracion.cs`, `src/MesaPartes.Infrastructure/Persistencia/Migraciones/`. Depende de T038 y T121.
- [ ] T123 [US5] Implementar los casos de uso de áreas y personal (invitar, modificar, baja con revocación de sesiones) y completar la activación de invitaciones para cuentas existentes: sesión activa de esa cuenta, correo de la invitación igual al correo verificado, rechazos `401` y `403 invitacion_no_corresponde` y auditoría de la activación y del rechazo. Cubre: FR-027, FR-028, FR-029, FR-048. Archivos: `src/MesaPartes.Application/Administracion/Areas.cs`, `src/MesaPartes.Application/Administracion/Personal.cs`, `src/MesaPartes.Application/Administracion/Invitaciones.cs`. Depende de T065, T119, T121 y T122.
- [ ] T124 [US5] Implementar el horario de atención, los días inhábiles (sin fechas pasadas, en `America/Lima`) y el puerto `ICalendarioInstitucional` con caché invalidada al cambiar la configuración. Cubre: FR-030, FR-031, FR-032. Archivos: `src/MesaPartes.Application/Administracion/Horario.cs`, `src/MesaPartes.Application/Administracion/DiasInhabiles.cs`, `src/MesaPartes.Application/Puertos/ICalendarioInstitucional.cs`, `src/MesaPartes.Infrastructure/Persistencia/CalendarioInstitucional.cs`. Depende de T056, T120 y T122.
- [ ] T125 [US5] Implementar los controladores `/admin/areas`, `/admin/personal`, `POST /admin/administrados/buscar` (DNI exacto en el cuerpo, con límite de solicitudes y la acción de auditoría `administrado.busqueda_para_restablecimiento`, solo para el administrador de la institución y solo para restablecer el segundo factor con T114), `/admin/horario`, `/admin/dias-inhabiles`, `GET /admin/auditoria` y `POST /cuenta/casilla/activar` (perfil de administrado de una cuenta de personal); la conformidad con el contrato debe pasar. Cubre: FR-010, FR-023, FR-027 a FR-031, FR-036, FR-048. Archivos: `src/MesaPartes.Api/Controladores/AdministracionController.cs`, `src/MesaPartes.Api/Controladores/AdministracionPersonalController.cs`, `src/MesaPartes.Api/Controladores/AuditoriaController.cs`. Depende de T067, T123 y T124.
- [ ] T126 [P] [US5] Implementar la pantalla 7 (panel de administración) y sus secciones de áreas, personal e invitaciones (con la acción de restablecer el segundo factor del personal), horario, días inhábiles y auditoría, con el diseño aprobado en T072. Cubre: FR-023, FR-027 a FR-031, FR-036. Archivos: `web/src/areas/institucion/`. Depende de T071, T072, T114 y T125.
- [ ] T127 [US5] Verificar la historia 5: ejecutar las pruebas de T118 a T120, recorrer el escenario E9 de `quickstart.md` y actualizar sus comandos reales. Cubre: FR-027 a FR-032, FR-048. Archivos: `specs/001-instituciones-auth-casilla/quickstart.md`. Depende de T126.

**Punto de control**: las cinco historias funcionan de forma independiente.

---

## Fase 9: Cierre

**Propósito**: pruebas de extremo a extremo, revisión de datos personales, cobertura, trazabilidad, despliegue y verificación final.

- [ ] T128 [APROBACIÓN] Instalar Playwright con sus navegadores y la integración de axe para pruebas de accesibilidad. Cubre: principios V y VII. Archivos: `e2e/package.json`, `e2e/playwright.config.ts`. Depende de T015.
- [ ] T129 [P] Escribir las pruebas de extremo a extremo de los flujos críticos con Playwright: registro completo del administrado, inicio de sesión con segundo factor, recuperación de contraseña, alta de institución por el superadministrador y aislamiento visible entre dos subdominios. Cubre: principio V, SC-001, SC-003. Archivos: `e2e/pruebas/registro.spec.ts`, `e2e/pruebas/acceso.spec.ts`, `e2e/pruebas/recuperacion.spec.ts`, `e2e/pruebas/instituciones.spec.ts`, `e2e/pruebas/aislamiento.spec.ts`. Depende de T103, T107, T117, T127 y T128.
- [ ] T130 [P] Ejecutar axe sobre las pantallas del prototipo implementadas y las pantallas añadidas, verificar el contraste WCAG 2.1 AA y el diseño de celular, y corregir lo que falle. Cubre: RNF-14, FR-037. Archivos: `e2e/pruebas/accesibilidad.spec.ts`. Depende de T128 y T129.
- [ ] T131 [APROBACIÓN] [OPCIONAL] Instalar k6 para las pruebas de rendimiento. Cubre: principio V, plan (objetivos de rendimiento). Archivos: `docs/desarrollo.md`.
- [ ] T132 [P] [OPCIONAL] Escribir la prueba de humo con k6 del inicio de sesión y del registro (p95 de lecturas menor de 300 ms y de inicio de sesión menor de 1,5 s) y anotar los resultados. Cubre: SC-001, SC-006. Archivos: `load/humo.js`, `load/README.md`. Depende de T103 y T131.
- [ ] T133 [P] Revisar que no hay datos personales en registros ni trazas: prueba de integración que ejecuta todos los escenarios con DNI, correos y celulares de prueba y busca esos valores y tokens en los registros y trazas capturados. Cubre: SC-007, FR-035, RNF-12. Archivos: `tests/MesaPartes.Api.IntegrationTests/Api/SinDatosPersonalesEnRegistrosTests.cs`. Depende de T066 y T127.
- [ ] T134 Verificar la cobertura de pruebas (mínimo 70 %), los resultados de CodeQL y de Dependabot, y corregir los huecos que aparezcan. Cubre: principio V. Archivos: `.github/workflows/ci.yml`, `tests/`. Depende de T129, T130 y T133.
- [ ] T135 Crear la matriz de trazabilidad: cada RF y RNF con su requerimiento funcional (indicando los diferidos), tareas, pruebas y commits. RNF-04 (datos personales cifrados) se mapea a FR-034 en la matriz. Cubre: principio VIII. Archivos: `docs/trazabilidad.md`. Depende de T134.
- [ ] T136 Actualizar `quickstart.md` y crear `docs/desarrollo.md` con los comandos y pasos reales (arranque, secretos, pruebas, linter, CI). Cubre: principio IX. Archivos: `specs/001-instituciones-auth-casilla/quickstart.md`, `docs/desarrollo.md`. Depende de T134.
- [ ] T137 Crear el `Dockerfile` del backend y el flujo de despliegue en GitHub Actions (construir la imagen, publicarla y desplegarla en Azure Container Apps con aprobación manual) y el despliegue del Worker. Cubre: R-17, principio III. Archivos: `src/MesaPartes.Api/Dockerfile`, `.github/workflows/despliegue.yml`. Depende de T134.
- [ ] T138 [MANUAL] Desplegar el entorno de pruebas completo. Cubre: R-01, R-17.
  1. En Azure, crear el entorno de *Container Apps* y la aplicación del backend; activar una identidad administrada y concederle los roles *Key Vault Crypto User* y *Key Vault Secrets User* sobre el vault de T046.
  2. Cargar en Key Vault y como secretos de la aplicación las cadenas de conexión de Neon (directa), de Upstash, las credenciales de R2, de Twilio y de Azure Communication Services, el secreto de origen del Worker y la clave de huella.
  3. Restringir el ingreso de la aplicación a los rangos de IP de Cloudflare y exigir el encabezado del secreto de origen.
  4. En GitHub, crear el entorno `pruebas` con aprobación requerida y cargar los secretos que usa `despliegue.yml`.
  5. Ejecutar el flujo de despliegue de T137; ejecutar las migraciones con el rol `mpv_migrador`.
  6. En Cloudflare, completar la variable `BACKEND_URL` del Worker con la dirección del backend, desplegar el Worker y comprobar `https://<subdominio>.mesadepartesvirtual.win`.
  7. Crear los dos superadministradores iniciales con el comando de arranque de T065 y avisar para ejecutar T139.
- [ ] T139 Verificar el entorno de pruebas recorriendo los escenarios E1 a E5 y E7 a E10 de `quickstart.md` contra los subdominios reales y registrar el resultado. Cubre: SC-001 a SC-009. Archivos: `docs/verificacion-pruebas.md`. Depende de T138.
- [ ] T140 Cerrar el módulo: revisar la verificación contra la constitución del plan, marcar la lista de calidad de la especificación, actualizar `docs/trazabilidad.md` con los commits finales y confirmar que el módulo cumple todos los criterios de éxito dentro del alcance de la entrega. Cubre: principios I a IX. Archivos: `specs/001-instituciones-auth-casilla/checklists/requirements.md`, `docs/trazabilidad.md`. Depende de T135, T136, T139 y T141.
- [ ] T141 [MANUAL] Hacer la prueba de usabilidad del registro y de la recuperación de contraseña con al menos 5 personas, con guion y registro de resultados. Cubre: SC-002, SC-009, SC-001. Archivos: `docs/usabilidad/guion.md`, `docs/usabilidad/resultados.md`. Depende de T139 (o de T103 y T112 si se hace en el entorno local).
  1. Reclutar a 5 personas o más sin experiencia técnica (por ejemplo, padres de familia o tutores); no deben ser parte del equipo. Explicar el objetivo y pedir su consentimiento verbal para anotar sus tiempos y observaciones sin registrar sus datos personales (usar los códigos P1, P2, P3...).
  2. Preparar el entorno de pruebas (T138) con proveedores reales de SMS y correo; si no está disponible, usar el entorno local mostrando los códigos de la bandeja de desarrollo solo al facilitador.
  3. Escribir el guion en `docs/usabilidad/guion.md`: tarea 1, registrarse en la institución de prueba hasta ver la casilla (meta: menos de 5 minutos y no más de 5 pasos); tarea 2, recuperar una contraseña olvidada (meta: menos de 3 minutos). Redactar las consignas en lenguaje cotidiano y sin dar ayuda durante la prueba.
  4. Ejecutar la prueba con cada persona: cronometrar cada tarea, contar los pasos, anotar los errores, las dudas y las veces que pidió ayuda, y si terminó en el primer intento.
  5. Registrar los resultados en `docs/usabilidad/resultados.md` con una tabla por participante (tiempo, pasos, éxito en el primer intento, observaciones) y las conclusiones.
  6. Calcular el porcentaje de éxito en el primer intento (meta: 90 %, SC-002) y los tiempos promedio (SC-001 y SC-009).
  7. Si no se alcanzan las metas, anotar los ajustes propuestos; se numeran como tareas nuevas y no se corrigen dentro de esta tarea.

---

## Dependencias y orden de ejecución

### Dependencias entre fases

- **Fase 1 (configuración inicial)**: sin dependencias; comienza de inmediato.
- **Fase 2 (prueba de concepto)**: depende de T025, que depende de T011; **T027 bloquea las tareas de usuarios** de la fase 3 (T035 en adelante en lo referente a Identity).
- **Fase 3 (fundamentos)**: depende de la fase 1 y de T027; **bloquea todas las historias**.
- **Fases 4 a 8 (historias)**: dependen de la fase 3. Las historias P1 (fases 4 a 6) preceden a las P2 (fases 7 y 8). La fase 6 (aislamiento) requiere los endpoints de las fases 4 y 5. Las historias 4 y 5 pueden avanzar en paralelo entre sí.
- **Fase 9 (cierre)**: depende de las historias que se vayan a entregar.

### Dependencias entre historias

- **US1** necesita del superadministrador con sesión y segundo factor (T063, T073) y del núcleo de invitaciones (T065), ambos en fundamentos.
- **US2** no depende de US1 salvo por la institución de prueba; usa la bandeja de salida y los códigos de fundamentos.
- **US3** valida lo construido en US1 y US2 y en los fundamentos; no añade endpoints.
- **US4** extiende el inicio de sesión de fundamentos; los restablecimientos del personal (T114) usan cuentas de personal creadas con accesorios de prueba y no esperan a US5.
- **US5** completa las invitaciones de personal (T123 depende de T065) y su pantalla (T126) incluye la acción de restablecer el segundo factor del personal de T114.
- Las pantallas que no tienen prototipo (T073, T087, T115, T116, T126) esperan la aprobación de T072.

### Dentro de cada historia

- Primero las pruebas (que deben fallar), luego el dominio y las entidades, luego los casos de uso, luego los controladores y al final las pantallas y la verificación.
- Las tareas [MANUAL] y [APROBACIÓN] se resuelven antes de la tarea de código que las necesita; ninguna tarea de código espera a las nubes o proveedores reales salvo donde "Depende de" lo indica (el desarrollo local usa Testcontainers y adaptadores falsos).

### Oportunidades de paralelismo

- Fase 1: T013, T016, T017, T020, T022 y T023 en paralelo tras sus requisitos.
- Fase 3: las configuraciones de EF T033, T034, T036 y T037; las pruebas T041, T048, T051, T054, T060, T062, T064 y T067; T053 junto a T068 y T071.
- Cada historia: todas las pruebas [P] de su fase al empezar y las pantallas [P] al terminar.
- Las tareas [MANUAL] (T024, T039, T044, T046, T057, T072, T088, T096, T100, T101, T138, T141) se hacen en paralelo al código.

### Ejemplo de ejecución en paralelo (inicio de la historia 1)

```text
T074 Pruebas unitarias del dominio de instituciones
T075 Pruebas de integración del registro y la resolución de instituciones
T076 Prueba de integración del primer administrador
```

---

## Plan de 4 a 5 días (alcance de la entrega)

Estimación de referencia para llegar al cierre del módulo en unos 4 a 5 días de trabajo, con las acciones [MANUAL] hechas en paralelo. Es un ritmo exigente; el orden de recorte de la siguiente sección es el margen de seguridad.

| Día | Foco | Tareas |
|-----|------|--------|
| 1 | Configuración inicial y prueba de concepto de Identity | T007 a T027 (T024 y las aprobaciones T007, T011, T014, T018, T025 al comienzo) |
| 2 | Fundamentos de datos: RLS, cifrado, auditoría y mensajería | T028 a T038, T041 a T043, T048 a T055 (T039 y T044 en paralelo) |
| 3 | Fundamentos restantes y US1 | T056, T059 a T073, T074 a T087 (T072 en paralelo, T088 en paralelo) |
| 4 | US2, US3 y US4 | T089 a T117 (T096 en paralelo) |
| 5 | US5 y cierre mínimo | T118 a T127, T129, T133 a T136, T140 (T137 a T139 si se despliega; T141, la prueba de usabilidad, con las personas disponibles) |

## Orden de recorte (si falta tiempo)

Recortar de arriba hacia abajo. Cada recorte exige confirmar la decisión, porque algunos tocan la constitución o la normativa:

1. **T131 y T132 (k6)**: opcionales; no afectan a ningún requerimiento.
2. **T130 (axe completo)**: reducir a las pantallas del flujo del administrado (registro, acceso, casilla).
3. **T040 y T058 (verificaciones contra Neon y Upstash)**: solo si no se despliega en la nube; el riesgo del pooler de Neon queda sin comprobar.
4. **T137 a T139 (despliegue y verificación en la nube)**: si la entrega se demuestra en el entorno local; conviene confirmarlo con la persona responsable del curso.
**NUNCA se recortan** (decisión de la persona responsable):

- **Los SMS reales (T099 a T102)**: la Ley 31736 exige las alertas por SMS como requisito de validez de la notificación. Los adaptadores falsos son solo para desarrollo y pruebas.
- **Key Vault (T045 a T047)**: el principio III de la constitución exige las claves de cifrado en Azure Key Vault en producción. El proveedor local de claves es solo para desarrollo y pruebas.

Si el tiempo no alcanza, se recortan los puntos 1 a 4 de arriba o se difieren más requerimientos mediante una nueva enmienda, pero estas dos tareas se mantienen.

## Estrategia de implementación

### Primero el alcance mínimo (fases 1 a 6)

1. Completar la fase 1 y la prueba de concepto de la fase 2, y aprobar T027.
2. Completar los fundamentos de la fase 3.
3. Entregar US1, luego US2 y luego US3 (P1). **Detenerse y validar** con los escenarios E1 a E5 de `quickstart.md`.
4. Desplegar a pruebas cuando convenga (T137 a T139 pueden adelantarse al terminar la fase 6).

### Entrega incremental

1. Fundamentos listos y puerta de decisión aprobada.
2. US1 → US2 → US3: cada historia añade valor sin romper las anteriores.
3. US4 y US5 (P2) en el orden que se prefiera o en paralelo.
4. Cierre: extremo a extremo, trazabilidad y despliegue.

### Notas

- Cada commit incluye su identificador (T### para la implementación, P### para el proceso) y un mensaje en español; el flujo de integración continua lo valida (T020).
- Ninguna tarea instala paquetes o herramientas por su cuenta: toda instalación está en una tarea [APROBACIÓN] y toda acción externa en una tarea [MANUAL].
- Si una prueba de una historia no falla antes de implementar, se revisa la prueba antes de continuar.
- Lo diferido por la enmienda 3 vuelve a entrar en una fase posterior con una nueva lista de tareas; el módulo 2 continuará la numeración de implementación en **T142**.
