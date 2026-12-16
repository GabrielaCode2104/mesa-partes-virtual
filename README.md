# Mesa de Partes Virtual

Plataforma web para que instituciones educativas atiendan sus trámites sin papel. Cada institución tiene su propio subdominio, su catálogo de trámites (TUPA) y su personal. El ciudadano presenta su solicitud con documentos en PDF, paga en línea si el trámite tiene costo, sigue su expediente y recibe la respuesta firmada en su casilla electrónica.

Este repositorio es el proyecto final del curso de Arquitectura de Software (2026 II). Se desarrolló con **desarrollo basado en especificaciones (SDD)** con Spec Kit, de modo que cada línea de código responde a una tarea aprobada en `specs/`.

## Qué hace el sistema

- **Módulo 1, instituciones, autenticación y casilla.** Alta de instituciones por el superadministrador, invitación del primer administrador, registro e inicio de sesión con segundo factor (TOTP) y casilla electrónica del administrado.
- **Módulo 2, trámites, pagos y derivación.** Catálogo TUPA por institución, presentación de trámites con PDF, pago con Mercado Pago, verificación de requisitos, observación y subsanación, derivación entre áreas con hoja de ruta, aprobación con firma electrónica simple, notificación en la casilla con constancia y reembolso manual.

Los roles son superadministrador, administrador de la institución, mesa de partes, responsable de área, dirección y administrado.

## Pila tecnológica

| Capa | Tecnología |
|------|------------|
| API | .NET 10, ASP.NET Core con controladores, EF Core 10, Hangfire, HybridCache |
| Base de datos | PostgreSQL con seguridad por filas (RLS) |
| Caché | Redis como nivel distribuido de HybridCache |
| Frontend | React, TypeScript, Vite, TanStack Query, Tailwind |
| Orquestación local | Aspire 13 |
| Borde | Worker de Cloudflare, CDN y DNS comodín |
| Archivos | Cloudflare R2, un bucket público de logotipos y uno privado de documentos |
| Servicios externos | Resend para correo, Mercado Pago para pagos, Twilio para SMS (apagado por defecto) |
| Pruebas | xUnit, Vitest, Playwright con axe, k6 |

No se usan MediatR ni AutoMapper. Las dependencias aprobadas están en `docs/licencias.md`.

## Arquitectura de alto nivel

```mermaid
flowchart LR
    U[Navegador del usuario] --> W[Worker de Cloudflare<br/>*.mesadepartesvirtual.win]
    W -->|archivos estáticos| CDN[CDN de Cloudflare<br/>web/dist]
    W -->|/api con secreto de origen| API[API .NET 10<br/>contenedor en Render]
    API --> PG[(PostgreSQL<br/>Neon)]
    API --> RD[(Redis<br/>Upstash)]
    API --> R2[(Cloudflare R2)]
    API --> MP[Mercado Pago]
    API --> RS[Resend]
    API -.->|apagado por defecto| TW[Twilio SMS]
    API --- HF[Hangfire<br/>trabajos en segundo plano]
    HF --> PG
```

La API se organiza en capas y una prueba de arquitectura (`tests/MesaPartes.Architecture.Tests`) vigila las dependencias.

- `Domain` no depende de nadie.
- `Application` depende solo de `Domain` y declara los puertos.
- `Infrastructure` implementa los puertos de `Application` (base de datos, caché, cifrado, correo, pagos, almacenes).
- `Api` solo expone los endpoints y el contrato.

Toda consulta a la base filtra por la institución activa, que se resuelve por el subdominio. Además, PostgreSQL aplica RLS con las variables de sesión que fija el interceptor de conexión. Los datos personales se cifran con una clave por institución. Los diagramas detallados están en `docs/arquitectura/`.

## Estructura de carpetas

| Carpeta | Contenido |
|---------|-----------|
| `src/MesaPartes.Domain` | Entidades, reglas de negocio y estados del expediente |
| `src/MesaPartes.Application` | Casos de uso, puertos y resultados |
| `src/MesaPartes.Infrastructure` | EF Core, migraciones, RLS, cifrado, caché, Hangfire, correo, pagos y almacenes |
| `src/MesaPartes.Api` | Controladores, contratos, configuración y Dockerfile |
| `src/MesaPartes.AppHost` | Orquestación local con Aspire |
| `src/MesaPartes.ServiceDefaults` | Configuración común de observabilidad y salud |
| `web/` | Aplicación React y TypeScript |
| `web/worker/` | Worker de Cloudflare |
| `web/e2e/` | Pruebas de extremo a extremo con Playwright |
| `tests/` | Pruebas unitarias, de integración y de arquitectura del backend |
| `tools/` | Scripts de apoyo (configuración inicial, publicación, k6, linter del contrato) |
| `docs/` | Arquitectura, despliegue, escalabilidad y evidencias de pruebas |
| `specs/` | Artefactos de la metodología SDD |
| `.github/` | Integración continua y validación de commits |

## Artefactos de SDD

Cada módulo tiene su carpeta en `specs/`.

| Artefacto | Módulo 1 | Módulo 2 |
|-----------|----------|----------|
| Especificación | `specs/001-instituciones-auth-casilla/spec.md` | `specs/002-tramites-pagos-derivacion/spec.md` |
| Plan | `plan.md` de su carpeta | `plan.md` de su carpeta |
| Investigación y decisiones | `research.md` de su carpeta | `research.md` de su carpeta |
| Tareas | `tasks.md` de su carpeta | `tasks.md` de su carpeta |
| Modelo de datos | `data-model.md` de su carpeta | `data-model.md` de su carpeta |
| Contrato OpenAPI | carpeta `contracts` de su módulo | `specs/002-tramites-pagos-derivacion/contracts/openapi.yaml` |
| Guía de validación | `quickstart.md` de su carpeta | `quickstart.md` de su carpeta |

La constitución del proyecto está en `.specify/memory/constitution.md`. Las reglas de trabajo están en `CLAUDE.md`. `docs/trazabilidad.md` relaciona requerimientos, tareas y pruebas.

Cada commit lleva un identificador de tres dígitos. Los de proceso (especificación, plan, tareas y enmiendas) usan el prefijo `P` y los de implementación el prefijo `T` con la tarea de `tasks.md`. Una prueba automática del CI valida ese formato.

## Cómo levantarlo en local

Requisitos. .NET 10 SDK (versión fijada en `global.json`), Node 26, Docker en ejecución, y Visual Studio 2026 o Visual Studio Code. No se necesitan cuentas de nube para desarrollar, porque los adaptadores falsos reemplazan al correo y al SMS y el modo de pago es simulado.

1. Configure los User Secrets de la API según `specs/001-instituciones-auth-casilla/quickstart.md`. Esa guía enumera los nombres de los secretos, como la clave maestra local y el secreto de origen. Genere los valores en su equipo y no los escriba en archivos del repositorio.
2. Instale las dependencias de la web con `npm ci` dentro de `web/`.
3. Levante todo con Aspire desde la raíz.

```powershell
dotnet run --project src/MesaPartes.AppHost --launch-profile http
```

Aspire inicia PostgreSQL y Redis en contenedores, la API, el Worker local y Vite. El panel de Aspire muestra las direcciones. La aplicación se abre en un subdominio local como `losandes.mpv.localhost:5173`.

4. Cree datos de prueba con `tools/dev/Configuracion-Inicial.ps1` y siga el recorrido de punta a punta de `specs/002-tramites-pagos-derivacion/quickstart.md`. El recorrido incluye el botón de cargar el TUPA de ejemplo y el pago simulado.

## Cómo correr las pruebas

| Tipo | Comando | Dónde |
|------|---------|-------|
| Backend, unitarias y de integración | `dotnet test MesaPartes.slnx` | raíz. Las de integración usan Testcontainers y necesitan Docker |
| Backend, sin las de nube | `dotnet test MesaPartes.slnx --filter "Categoria!=Cloud"` | raíz. Las de categoría Cloud usan Neon y R2 reales con secretos propios |
| Frontend | `npm run test` y `npm run typecheck` | `web/` |
| Worker | `npm test` | `web/worker/` |
| Extremo a extremo | `npm run e2e` y luego `npm run e2e:criterio` | `web/`, con el stack levantado y `web/.env.e2e` |
| Carga | `k6 run tools/carga/humo.js` y `tools/carga/local-estres.js` | raíz, con el stack levantado |

Las cuentas de las pruebas E2E llegan por variables de entorno desde `web/.env.e2e`, que Git ignora. La plantilla y el criterio de aprobación están en `docs/pruebas-e2e.md`. Los comandos y umbrales de k6 están en `docs/pruebas-de-carga.md`. Los resultados reales están en `docs/evidencias/resumen-de-pruebas.md`.

## Integración continua y despliegue

El flujo de GitHub Actions (`.github/workflows/ci.yml`) corre en cada push y en cada pull request.

- Valida el identificador y el español de los commits.
- Revisa el contrato OpenAPI con un linter propio.
- Verifica tipos, prueba y compila el frontend y el Worker, con auditoría de dependencias.
- Compila el backend en Release, corre todas las pruebas con cobertura y exige **90 % de líneas** en dos grupos, `Domain` con `Application` e `Infrastructure` con `Api`.

CodeQL corre en un flujo aparte. Las acciones están fijadas por hash y Dependabot las mantiene al día. La publicación de la rama se hace solo con `tools/dev/Publicar.ps1`, que verifica la rama y el árbol limpio antes de enviar.

El despliegue **no está automatizado en el CI**, se hace a mano desde los paneles siguiendo `docs/despliegue-render.md`.

- **API.** Contenedor construido con `src/MesaPartes.Api/Dockerfile` y ejecutado en Render, con comprobación de salud en `/alive`. Toda la configuración llega por variables de entorno de Render. Las migraciones se aplican antes de desplegar, con el modo `--migrar`.
- **Frontend y Worker.** Se construye `web/` y se despliega el Worker con Wrangler, que sirve la aplicación desde el borde y reenvía `/api/*` a Render con un secreto de origen.
- **Datos.** PostgreSQL en Neon, Redis en Upstash y archivos en R2.

## Dominio y demostración

La plataforma usa el dominio `mesadepartesvirtual.win` con DNS comodín, de modo que cada institución atiende en su subdominio. La demostración pública, de solo lectura para las pruebas de carga, está en `demo.mesadepartesvirtual.win`. El dominio raíz y `www` alojan un laboratorio anterior que se mantiene aparte.

## Limitaciones conocidas

El detalle completo, con la tarea de cada una, está en la sección «Desviaciones de TDD y limitaciones conocidas» de `specs/002-tramites-pagos-derivacion/tasks.md`.

- El asistente virtual (chatbot) queda como alcance diferido, porque no figura en la rúbrica.
- El pago funciona en modo de prueba de Mercado Pago, no cobra dinero real.
- El canal de SMS está apagado por defecto y los avisos salen por correo.
- Tres escenarios E2E son manuales porque usan códigos de un solo uso que llegan por correo.
- Las mediciones de carga son locales y limitadas por un equipo de 7,8 GB de RAM.
- La firma es electrónica simple, no una firma digital con certificado acreditado.
- El plan gratuito de Render duerme el servicio tras un tiempo sin uso, así que la primera solicitud puede tardar.

## Documentación adicional

- `docs/arquitectura/` con los diagramas C4, componentes, despliegue, secuencias y modelo entidad-relación.
- `docs/escalabilidad.md` con lo implementado y las propuestas futuras para escalar.
- `docs/evidencias/resumen-de-pruebas.md` con los resultados de E2E, k6 y cobertura.
- `docs/despliegue-render.md`, `docs/pruebas-e2e.md` y `docs/pruebas-de-carga.md`.
