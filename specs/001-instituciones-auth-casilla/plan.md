# Plan de implementación: Módulo 1 — Instituciones, autenticación y casilla electrónica

**Rama**: `001-instituciones-auth-casilla` | **Fecha**: 2026-11-22 | **Especificación**: [spec.md](./spec.md)

**Entrada**: especificación aprobada del módulo 1 (FR-001 a FR-048, RNF-14, con el alcance recortado por la enmienda 3) y constitución v1.0.0.

**Estado**: borrador para revisión. Este plan no implementa código; la implementación se hace solo con tareas aprobadas de `tasks.md` (principio IX).

## Resumen

El módulo 1 entrega la base de la plataforma multiinstitucional: el registro de instituciones con su identidad visual y su subdominio, el registro y la autenticación de los usuarios con segundo factor, la casilla electrónica (solo estructura y bandeja vacía), los roles y la configuración institucional (áreas, personal, horario y días inhábiles), todo con aislamiento total entre instituciones y datos personales cifrados.

**Enfoque técnico** (detalle en [research.md](./research.md)):

- Monolito modular en capas (Domain, Application, Infrastructure, Api) con puertos y adaptadores, orquestado con Aspire 13.
- La institución se resuelve por el subdominio en un middleware. El aislamiento tiene dos capas independientes: filtros globales de EF Core y Row-Level Security de PostgreSQL con una variable de sesión por conexión.
- **API en el mismo origen de cada institución** (opción B de R-01), servida por el Worker de Cloudflare, con cookie `__Host-` de sesión de servidor atada al subdominio; así las sesiones no se trasladan entre subdominios.
- ASP.NET Core Identity con datos personales cifrados (AES-256-GCM, cifrado de sobre con claves en Azure Key Vault) e índices ciegos HMAC-SHA256 para DNI y correo.
- Segundo factor TOTP con códigos de recuperación y restablecimiento por el administrador de la institución (la recuperación por autoservicio con espera de 24 horas está diferida).
- Correo y SMS detrás de puertos, con adaptadores reales y falsos y bandeja de salida; auditoría en tabla propia sin datos personales.
- Frontend React + TypeScript + Vite con los tokens de diseño de RNF-14 y los 14 prototipos aprobados como referencia ([docs/prototipos/README.md](../../docs/prototipos/README.md)).

## Alcance de la entrega (enmienda 3)

El proyecto completo debe estar listo alrededor del 6 de diciembre de 2026 (unas dos semanas), por lo que este módulo se recorta para poder implementarse en unos 4 a 5 días de trabajo. Se difieren, sin borrarlos ni renumerarlos (ver la sección "Diferido a una fase posterior" de la especificación):

| Diferido | Efecto en el diseño |
|----------|---------------------|
| FR-023 parcial: recuperación del administrado por autoservicio con espera de 24 horas | Sin tabla `recuperaciones_segundo_factor`, sin trabajo de espera ni recordatorios y sin endpoints de autoservicio. Hangfire se mantiene solo para la bandeja de salida y la limpieza |
| FR-041: cambio de correo o celular | Sin endpoints `/cuenta/contacto/*` ni propósitos de código de cambio de contacto |
| FR-042: corrección de subdominio con redirección | El subdominio es una columna única de la institución; sin historial, sin redirección `308` y sin reserva de subdominios anteriores |
| FR-044 parcial: restablecimiento del segundo factor entre superadministradores y su gestión por la interfaz | Los dos superadministradores se crean en la configuración inicial; se mantiene la restricción de datos que impide dejar menos de dos activos |
| FR-046: corrección de DNI y nombres | Sin endpoints de búsqueda por DNI ni de corrección; sin dato anterior protegido en la auditoría |
| FR-047: identidad visual editable por el administrador de la institución | El superadministrador registra y edita logotipo y color; sin pantalla 13 |

**Se mantienen**: aplicación autenticadora y códigos de recuperación; restablecimiento del segundo factor del personal por el administrador de la institución (FR-023) y del administrador de la institución por el superadministrador (FR-040); subdominio único, válido y no reservado (FR-002); FR-048 (activación con cuenta existente); aislamiento, cifrado y auditoría.

**Administrado sin aplicación ni códigos de recuperación**: no queda sin salida. El administrador de la institución puede restablecerle el segundo factor, ante solicitud de la persona y con registro en la auditoría; se reutilizan el endpoint `POST /admin/personal/{usuarioId}/restablecer-segundo-factor` y la tarea T114, y la persona se localiza con `POST /admin/administrados/buscar` (DNI en el cuerpo, con límite de solicitudes y auditoría), implementado en T125. Los dos superadministradores iniciales se crean con un comando de configuración inicial de un solo uso, no con un endpoint.

## Convención de identificadores de commit

Desde la enmienda 3, los commits del proceso de especificación (especificación, plan, tareas y enmiendas) usan el prefijo **P** (P007, P008, ...). Los commits de implementación usan el prefijo **T** y el identificador de su tarea de `tasks.md`.

- Los commits T000 a T006 ya existentes se conservan como están.
- La numeración de cada prefijo es continua y no se reutiliza. Las tareas de implementación de `tasks.md` empiezan en T007.
- Todo commit lleva su identificador y un mensaje en español. El validador de commits de la integración continua acepta el patrón `^(P|T)[0-9]{3}` (tarea de configuración de CI, ver `tasks.md`).
- Los commits de `dependabot[bot]` quedan exentos del validador. Dependabot redacta sus mensajes en inglés ("Bump ... from X to Y") y no puede llevar un identificador P o T de este proyecto, así que el trabajo `commits` de `ci.yml` se omite cuando el actor es `dependabot[bot]`. Sus Pull Requests siguen pasando por el resto de los chequeos (compilación, pruebas, cobertura, linter y auditoría), y quien los combina conserva el control: si se combinan con "squash", el mensaje final debe llevar su identificador y estar en español.
- La constitución (principio VIII) y `CLAUDE.md` mencionan el identificador de tarea con el ejemplo T012; el prefijo P es una extensión de esa convención para el proceso. Una enmienda de `CLAUDE.md` que lo mencione queda a decisión de la persona responsable.

## Contexto técnico

**Lenguaje y versión**: C# sobre .NET 10 (backend); TypeScript con React y Vite (frontend).

**Dependencias principales** (propuestas; su instalación requiere tareas aprobadas y consulta previa según `CLAUDE.md`):

| Área | Paquetes y herramientas |
|------|-------------------------|
| Web y datos | ASP.NET Core Web API con controladores, EF Core 10 con Npgsql, ASP.NET Core Identity |
| Validación y resiliencia | FluentValidation, limitador de solicitudes nativo, `Microsoft.Extensions.Http.Resilience` |
| Caché | HybridCache con Redis |
| Segundo plano | Hangfire con almacenamiento PostgreSQL |
| Cifrado y secretos | `System.Security.Cryptography` (AES-GCM, HMAC), Azure Key Vault (SDK de claves) con identidad administrada |
| Archivos | SDK de AWS S3 para .NET contra la API compatible de Cloudflare R2 |
| Orquestación y telemetría | Aspire 13 (AppHost y ServiceDefaults), OpenTelemetry |
| Frontend | React, React Router, TanStack Query, Tailwind CSS 4, shadcn/ui, React Hook Form, Zod |
| Pruebas | xUnit, `WebApplicationFactory`, Testcontainers (PostgreSQL), NetArchTest, Coverlet, Playwright con axe |
| Rendimiento | k6 (herramienta nueva, a aprobar; **obligatorio** desde P019: la rúbrica del curso lo evalúa y verifica el criterio 10 de T027) |

Sin MediatR ni AutoMapper (principio VI). La lista de paquetes concretos y sus versiones se fija en la primera tarea de cada proyecto.

**Almacenamiento**: PostgreSQL (datos, Identity, Hangfire en esquema propio), Redis (caché L2 de HybridCache), Cloudflare R2 (logotipos), Azure Key Vault (claves).

**Pruebas**: ver R-16 en [research.md](./research.md): xUnit, integración con Testcontainers, NetArchTest, Playwright, cobertura mínima de 90 % de líneas con Coverlet, medida por separado en Domain y Application, y en Infrastructure y Api (cobertura de ramas solo reportada).

**Validación del contrato OpenAPI**: la validación de `contracts/openapi.yaml` (sintaxis y reglas de estilo) se hará en el flujo de integración continua (CI) con un linter de OpenAPI, como parte de las tareas. La herramienta concreta se propone y se aprueba en esa tarea; no se instala nada antes. Además de la sintaxis, la tarea incluye una regla del linter o una prueba que impide datos personales (DNI, correo, celular, nombres) **y tokens** de un solo uso en rutas y parámetros de consulta (RNF-12, FR-035).

**Plataforma de destino**: backend en Azure Container Apps (contenedor Linux) [**enmienda 24 del módulo 2, P156, 2026-12-13**: por el bloqueo de la cuenta de Azure, el contenedor corre en Render y la clave maestra está en una variable de entorno secreta de Render en lugar de Key Vault, sin cambios de arquitectura; ver `specs/002-tramites-pagos-derivacion/research.md`, R-227]; frontend en Cloudflare Workers con activos estáticos y ruta comodín `*.mesadepartesvirtual.win`; navegadores modernos en celular y escritorio.

**Tipo de proyecto**: aplicación web (API más aplicación de una sola página) con orquestación.

**Objetivos de rendimiento** (propuestos, a validar con la prueba de humo de `load/`):

- Lecturas simples (identidad de la institución, sesión, casilla): p95 menor de 300 ms.
- Inicio de sesión y registro: p95 menor de 1,5 s (incluye el costo deliberado del hash de contraseña).
- Alta de una institución nueva operativa en menos de 10 minutos de trabajo humano (SC-006).
- Registro del administrado en 3 pasos y menos de 5 minutos (SC-001).

**Restricciones**:

- Aislamiento total entre instituciones verificado con pruebas (SC-003).
- Ningún dato personal en registros ni trazas (SC-007).
- Backend sin estado: cualquier réplica atiende cualquier solicitud.
- WCAG 2.1 AA verificado; diseño primero para celular.
- La solución abre y compila en Visual Studio 2026.

**Escala y alcance**: de 3 a 50 instituciones, hasta unos 10 000 usuarios por institución, 14 pantallas de interfaz, 48 requerimientos funcionales (FR-001 a FR-048; 4 diferidos por completo y 2 de forma parcial, ver "Alcance de la entrega") y el requerimiento no funcional RNF-14. Los valores de escala son supuestos de dimensionamiento, no compromisos contractuales.

## Verificación contra la constitución

*Puerta: debe aprobarse antes de la fase 0 y re-evaluarse tras el diseño de la fase 1.*

Resultado de la evaluación inicial y de la posterior al diseño: **sin violaciones**. Las tensiones identificadas se resolvieron en el diseño y se registran en la columna "Evidencia y mitigación".

| Principio | Cumple | Evidencia y mitigación |
|-----------|--------|------------------------|
| **I. Cumplimiento normativo** (Leyes 27444, 31736 y 29733) | Sí | La especificación vincula cada requerimiento con la norma. Ley 31736: aceptación expresa de los términos de notificación (FR-015) con constancia versionada en `aceptaciones`; el módulo expone `ICalendarioInstitucional` con horario y días inhábiles para que el módulo de notificaciones cumpla "solo días hábiles y horario de atención" (R-18). El envío de alertas de notificaciones (correo y SMS como requisito de validez) queda fuera del módulo 1 y sus adaptadores se construyen aquí. Ley 29733: cifrado por campo, minimización (clarificación 5), conservación (R-21). Plazos y flujos de derechos ARCO quedan diferidos a un módulo posterior y están registrados |
| **II. Aislamiento multiinstitucional** | Sí | Dos capas: filtros globales de EF Core por `institucion_id` y RLS de PostgreSQL con rol sin `BYPASSRLS`, `FORCE ROW LEVEL SECURITY` y variable de sesión por conexión (R-02). Contexto de plataforma sin acceso a tablas de institución (R-02 punto 6). Pruebas obligatorias: lectura y escritura cruzada por API; `IgnoreQueryFilters` sigue devolviendo cero filas por RLS; SQL directo con otra institución; variable ausente (R-16). Toda consulta filtra por institución activa |
| **III. Seguridad primero** | Sí | AES-256-GCM con claves en Azure Key Vault en producción y User Secrets en desarrollo (R-05); hash de Identity para contraseñas (R-04); secretos solo en User Secrets, variables de entorno o Key Vault (R-17); auditoría sin datos personales (R-12); redacción de registros (R-20). *Tensión resuelta*: Identity guarda datos en claro por defecto; se resuelve usándolo solo para contraseña, bloqueo, TOTP y códigos de recuperación, con el nombre de usuario como índice ciego del DNI y los datos personales en columnas propias cifradas con datos asociados completos, sin `ProtectPersonalData` (R-04, enmienda P016, validada por la prueba de concepto de T026) |
| **IV. Pagos seguros** | No aplica | El módulo 1 no incluye pagos. Se deja el puerto de idempotencia y la regla de monto en servidor para el módulo de pagos |
| **V. Pruebas obligatorias** | Sí | xUnit por regla de negocio, integración por endpoint con Testcontainers (PostgreSQL real, necesario para RLS), Playwright en flujos críticos, NetArchTest para capas, cobertura de líneas ≥ 90 % por grupo con Coverlet (R-16). El plan define las pruebas por requerimiento en la sección de trazabilidad |
| **VI. Arquitectura** | Sí | Capas con dependencias de la regla (Domain sin dependencias; Application solo Domain; Infrastructure implementa interfaces de Application; Api solo expone endpoints). ASP.NET Core 10 con controladores, EF Core 10, PostgreSQL, Aspire 13, OpenTelemetry, React + TypeScript + Vite; sin MediatR ni AutoMapper. *Tensión resuelta*: los contadores del limitador nativo viven en memoria de cada réplica; los límites críticos para la seguridad se aplican con contadores en PostgreSQL y las sesiones viven en tabla más caché distribuido, de modo que el backend sigue sin estado (R-03, R-11). Solución `.slnx` para Visual Studio 2026 |
| **VII. Accesibilidad y simplicidad** | Sí | Registro en 3 pasos (máximo 5), formularios con etiquetas reales y errores asociados, WCAG 2.1 AA verificado con axe y regla de contraste en el servidor (FR-006); sin elementos de módulos posteriores en pantalla (ver [docs/prototipos](../../docs/prototipos/README.md)) |
| **VIII. Trazabilidad** | Sí | Matriz de la sección "Trazabilidad" enlaza RF/RNF → FR → componentes → pruebas; las tareas y los commits llevarán su identificador (T0nn) y el requerimiento |
| **IX. SDD estricto** | Sí | Este plan no implementa código; la implementación espera `tasks.md` aprobado. Las herramientas y paquetes nuevos (incluido k6) se instalan solo en tareas aprobadas. El agente actúa solo como implementador de tareas aprobadas |
| **Restricciones técnicas y de seguridad** | Sí | Consulta previa antes de instalar paquetes, borrar archivos o cambiar la arquitectura; respuestas y comentarios en español; sin datos personales en registros (R-20); tratamiento conforme a la Ley 29733 (R-21) |
| **Flujo y puertas de calidad** | Sí | Compilación, pruebas unitarias, de integración y de arquitectura en verde, cobertura de líneas ≥ 90 % en cada uno de los dos grupos (Domain y Application; Infrastructure y Api), revisión de secretos y Playwright en flujos críticos antes de cada entrega (ver [quickstart.md](./quickstart.md)) |

### Re-evaluación tras el diseño de la fase 1

El modelo de datos ([data-model.md](./data-model.md)) y el contrato ([contracts/openapi.yaml](./contracts/openapi.yaml)) mantienen todas las conclusiones anteriores:

- Ninguna tabla de institución queda sin `institucion_id`, filtro y política RLS; las excepciones (`instituciones`, `subdominios`, `claves_institucion`, `textos_legales`, usuarios de plataforma) tienen política propia documentada.
- Ningún endpoint recibe el identificador de institución del cliente; las rutas `/api/plataforma/*` solo existen en el contexto de plataforma.
- Ningún campo de respuesta devuelve datos personales completos de otras personas: el DNI y el correo se enmascaran en todas las respuestas (la búsqueda exacta por DNI para corregir identidad, FR-046, está diferida).

## Estructura del proyecto

### Documentación de esta funcionalidad

```text
specs/001-instituciones-auth-casilla/
├── spec.md              # Especificación aprobada
├── plan.md              # Este documento
├── research.md          # Decisiones técnicas (R-01 a R-22)
├── data-model.md        # Modelo de datos con diagrama entidad-relación
├── quickstart.md        # Guía de validación de punta a punta
├── contracts/
│   └── openapi.yaml     # Contrato de la API (OpenAPI 3.1)
├── checklists/
│   └── requirements.md  # Lista de calidad de la especificación
└── tasks.md             # Lo genera /speckit-tasks (no existe todavía)

docs/prototipos/
└── README.md            # Enlace y lista de las 14 pantallas aprobadas
```

### Código fuente (raíz del repositorio)

La estructura es la propuesta (src/, web/, tests/, e2e/ y load/). Por módulo, el código se agrupa por funcionalidad dentro de cada capa, de modo que los módulos posteriores (trámites, pagos, expedientes) se agreguen como carpetas hermanas sin cambiar la arquitectura.

```text
MesaPartes.slnx

src/
├── MesaPartes.Domain/
│   ├── Instituciones/        # Institución, Subdominio (reglas y nombres reservados), IdentidadVisual, contraste
│   ├── Identidad/            # Usuario, PerfilPersonal, Casilla, Rol, reglas de segundo factor
│   ├── Configuracion/        # Área, HorarioDeAtencion, DiaInhabil
│   ├── Auditoria/            # EventoDeAuditoria y catálogo de acciones
│   └── Compartido/           # Resultado, errores de dominio, IReloj
├── MesaPartes.Application/
│   ├── Instituciones/        # Casos de uso de plataforma y de identidad visual, validadores
│   ├── Registro/             # Registro del administrado y verificación
│   ├── Autenticacion/        # Sesión, segundo factor, recuperación de contraseña y del segundo factor
│   ├── Cuenta/               # Cambio de contraseña, de contacto y del segundo factor propios
│   ├── Casilla/
│   ├── Administracion/       # Áreas, personal, invitaciones, horario y días inhábiles
│   ├── Auditoria/
│   ├── Puertos/              # IEnviadorDeCorreo, IEnviadorDeSms, IAlmacenDeLogotipos, IProtectorDeDatos, ICalendarioInstitucional, IReloj, IContextoDeInstitucion
│   └── Compartido/
├── MesaPartes.Infrastructure/
│   ├── Persistencia/         # DbContext, configuraciones, migraciones, interceptor de conexión, políticas RLS
│   ├── Identidad/            # Almacén de usuarios de Identity, índice ciego, protector de campos, contexto de cifrado e interceptores de cifrado
│   ├── Cifrado/              # Cifrado de sobre, proveedor de claves (Key Vault y local)
│   ├── Mensajeria/           # Adaptadores reales y falsos de correo y SMS, bandeja de salida
│   ├── Almacenamiento/       # Adaptador de R2 y saneado de logotipos
│   ├── Cache/                # HybridCache y Redis
│   └── TareasEnSegundoPlano/ # Trabajos de Hangfire
├── MesaPartes.Api/
│   ├── Controladores/        # Un controlador por área funcional (solo exponen endpoints)
│   ├── Middleware/           # Resolución de institución, contexto, manejo de errores (RFC 9457)
│   └── Configuracion/        # Cookies, limitación de solicitudes, autorización por rol
├── MesaPartes.AppHost/       # Orquestación con Aspire 13
└── MesaPartes.ServiceDefaults/

web/                          # React + TypeScript + Vite
├── src/
│   ├── areas/                # administrado/, institucion/, plataforma/
│   ├── componentes/          # shadcn/ui y componentes propios (sello, filete, bandeja)
│   ├── api/                  # Cliente generado desde openapi.yaml y TanStack Query
│   ├── estilos/              # Tokens de Tailwind (RNF-14)
│   └── rutas/
└── worker/                   # Worker de Cloudflare: enrutamiento de /api y cabeceras de seguridad

tests/
├── MesaPartes.Domain.Tests/          # Unitarias de reglas de dominio
├── MesaPartes.Application.Tests/     # Unitarias de casos de uso
├── MesaPartes.Api.IntegrationTests/  # Endpoints, aislamiento y RLS con Testcontainers
└── MesaPartes.Architecture.Tests/    # NetArchTest

e2e/                          # Playwright
load/                         # Pruebas de humo de rendimiento (k6)
```

**Decisión de estructura**: se agrupa por funcionalidad dentro de cada capa para que cada requerimiento sea fácil de ubicar y para que las reglas de NetArchTest apliquen por capa. Los trabajos de segundo plano viven en Infrastructure y solo llaman a casos de uso de Application. El Worker de Cloudflare vive junto al frontend porque se despliega con él.

### Reglas de capas que se verifican con NetArchTest

1. `Domain` no depende de ningún proyecto ni de EF Core, Identity, ASP.NET ni paquetes de infraestructura.
2. `Application` depende solo de `Domain`.
3. `Infrastructure` implementa las interfaces de `Application`; nadie referencia tipos de `Infrastructure` salvo la composición en `Api` y `AppHost`.
4. `Api` solo contiene controladores, middleware y configuración; no contiene reglas de negocio ni acceso a datos.
5. Ninguna referencia a MediatR ni a AutoMapper.
6. Toda entidad con `institucion_id` implementa `IPerteneceAInstitucion` y tiene filtro global; `IgnoreQueryFilters` solo aparece en la lista autorizada.

## Tokens de diseño (RNF-14) como configuración de Tailwind

Se define la identidad visual como configuración de Tailwind CSS 4 (configuración en CSS con `@theme`), compartida por todo el frontend y pensada para que shadcn/ui la herede. Es configuración, no implementación de pantallas.

```css
@theme {
  /* Paleta base (RNF-14) */
  --color-pergamino: #F3EBDD;      /* fondo */
  --color-papel-viejo: #E6D7B8;    /* tarjetas */
  --color-tinta-sepia: #3B2A1A;    /* texto */
  --color-lacre: #7A2E22;          /* acciones principales */
  --color-cuero-verde: #2F4A3A;    /* estados positivos */
  --color-dorado: #A8823F;         /* solo decorativo: filetes, ornamentos */

  /* Apoyos derivados de los prototipos */
  --color-papel-claro: #FBF6EC;    /* campos de formulario y texto sobre lacre */
  --color-tinta-suave: #5C4630;    /* texto secundario */
  --color-tinta-tenue: #6E5232;    /* etiquetas y ayudas */
  --color-filete: #C9B793;         /* bordes y separadores */
  --color-borde-campo: #B9A57F;    /* borde de campos */
  --color-lacre-oscuro: #5A1F16;   /* hover de acciones principales */

  /* Acento institucional: lo reemplaza la institución en tiempo de ejecución */
  --color-institucion: #1F4E79;

  /* Tipografías */
  --font-titulo: "Libre Baskerville", Georgia, serif;
  --font-texto: "Source Serif 4", Georgia, serif;

  /* Tamaños mínimos para uso por padres sin experiencia técnica */
  --text-base: 1rem;               /* 16 px: cuerpo */
  --text-campo: 1.0625rem;         /* 17 px: campos y botones */
  --radius-control: 6px;
  --radius-tarjeta: 8px;
}
```

**Reglas de uso**

- **Dorado**: solo decorativo (filetes, rombos separadores, ornamentos). No se usa para texto ni para información esencial; sobre el pergamino su contraste es de aproximadamente 3:1, por debajo del 4,5:1 exigido al texto (decisión aprobada).
- **Contrastes verificados de la paleta** (calculados con la fórmula de WCAG; se confirman con una prueba automatizada y con axe): sepia sobre pergamino ≈ 11,6:1; lacre sobre pergamino ≈ 7,9:1; papel claro sobre lacre ≈ 8,7:1; cuero verde sobre pergamino ≈ 8,2:1; tinta suave sobre pergamino ≈ 7,5:1; tinta tenue sobre pergamino ≈ 6,1:1 y sobre papel viejo ≈ 5,1:1. El texto y los elementos esenciales usan solo estas combinaciones.
- **Color institucional**: acento que acompaña la identidad (anillo del logotipo, insignias, vista previa). No reemplaza la paleta base ni se usa como fondo de texto; la institución solo puede elegir colores con contraste ≥ 4,5:1 sobre el pergamino (FR-006). Se aplica como variable CSS por institución al cargar `/api/institucion/actual`.
- **Sellos y filetes**: dos componentes reutilizables. *Sello*: insignia circular con borde de 2 px, texto en mayúsculas con espaciado de letras y rotación leve; el color comunica el estado (cuero verde para positivo, lacre para rechazo o aviso) y siempre lleva texto, no solo color. *Filete*: línea de 1 px en dorado con un rombo central, de uso solo decorativo. Sin texturas de imagen pesadas.
- **Tipografías**: Libre Baskerville para títulos y Source Serif 4 para textos y formularios, alojadas en el propio sitio con Fontsource (licencia OFL-1.1), con `display=swap` y con alternativa del sistema; no se usa Google Fonts ni otro CDN, para no transferir datos de los visitantes a terceros (Ley 29733) ni depender de un servicio externo en la política de seguridad de contenido.
- **Celular primero**: objetivos táctiles de al menos 44 px de alto, columna única, `min-height` de 48 px en botones principales (como en los prototipos).

## Referencias de interfaz

Los 14 prototipos aprobados se listan en [docs/prototipos/README.md](../../docs/prototipos/README.md). Correspondencia con el diseño:

| Prototipo | Áreas del frontend | Endpoints principales |
|-----------|--------------------|-----------------------|
| 1 a 3 Registro | `areas/administrado/registro` | `POST /registro`, `POST /registro/{id}/verificar`, `POST /registro/{id}/reenviar`, `GET /textos-legales` |
| 4 Casilla | `areas/administrado/casilla` | `GET /casilla` |
| 5 y 6 Inicio de sesión y segundo factor | `areas/comun/acceso` | `POST /auth/iniciar-sesion`, `POST /auth/segundo-factor`, `POST /auth/segundo-factor/recuperacion`, `/cuenta/segundo-factor` (la recuperación por autoservicio está diferida) |
| 7 Panel de administración | `areas/institucion/*` | `/admin/areas`, `/admin/personal`, `/admin/administrados/buscar` (DNI en el cuerpo, solo para restablecer el segundo factor), `/admin/horario`, `/admin/dias-inhabiles`, `/admin/auditoria`; activación de invitaciones con `/invitaciones/consultar`, `/invitaciones/codigos` y `/invitaciones/activar` (token en el cuerpo) |
| 8 y 14 Superadministrador | `areas/plataforma/*` | `/plataforma/instituciones` (registro, lista, edición, logotipo, desactivar y reactivar, restablecer el segundo factor del administrador), `POST /plataforma/instituciones/buscar` (término y página en el cuerpo, nunca en la consulta), `/plataforma/subdominios/disponibilidad` |
| 9 Portada | `areas/comun/portada` | `GET /institucion/actual` |
| 10 Olvidé mi contraseña | `areas/comun/acceso` | `POST /auth/contrasena/olvide`, `POST /auth/contrasena/restablecer` |
| 11 Mi cuenta | `areas/administrado/cuenta` | `GET /cuenta`, `PUT /cuenta/contrasena`, `/cuenta/segundo-factor` (el cambio de correo y celular está diferido, FR-041) |
| 12 Institución no encontrada | `areas/comun/error` | respuestas `404` y `403` de `GET /institucion/actual` |
| 13 Identidad visual (administrador de la institución) | DIFERIDO (FR-047) | No se implementa en esta entrega; el superadministrador edita la identidad desde la pantalla 14 |

Elementos de los prototipos fuera del módulo 1 (accesos a trámites y expedientes, asistente virtual, pestaña "Trámites"): no se implementan y se dejan ocultos o deshabilitados.

**Diferencias detectadas entre los prototipos y la especificación** (a resolver en las tareas, sin cambiar el alcance):

- La pantalla de inicio de sesión usa DNI y contraseña; la especificación solo dice "credenciales". El plan adopta DNI y contraseña (el DNI es el nombre de usuario de Identity).
- El prototipo 11 ofrece "Solicitar corrección a la institución" y los botones "Cambiar" de correo y celular. Como FR-041 y FR-046 están diferidos, en esta entrega esos controles se ocultan y los datos de identidad y de contacto se muestran solo de lectura.
- La pantalla 8 muestra la subida del logotipo durante el alta. El contrato lo resuelve en dos pasos del mismo flujo de la interfaz: `POST /plataforma/instituciones` crea la institución y `PUT /plataforma/instituciones/{id}/logotipo` sube el logotipo (FR-001, FR-003) con la misma validación de FR-006. El superadministrador gestiona el logotipo desde el contexto de plataforma; la edición por el administrador de la institución (FR-047) está diferida.
- La pantalla 14 lista las acciones de gestión de una institución; en esta entrega se muestran solo editar nombre, tipo, logotipo y color, desactivar y reactivar, y restablecer el segundo factor de su administrador. La corrección del subdominio queda oculta (FR-042 diferido).

## Enlaces con token (correo y SMS)

Ningún token ni dato personal viaja en la ruta ni en la consulta de la API; así no quedan en los registros del servidor ni de Cloudflare (RNF-12, FR-035). Todos los enlaces con token de un solo uso siguen esta regla (el enlace de cancelación de la recuperación del segundo factor sigue la misma regla cuando se implemente, FR-023 diferido):

| Enlace | Ruta de la interfaz | Endpoint que recibe el token en el cuerpo |
|--------|---------------------|-------------------------------------------|
| Activar invitación | `/invitacion#token=...` | `POST /invitaciones/consultar`, `POST /invitaciones/codigos`, `POST /invitaciones/activar` |
| Restablecer contraseña | `/restablecer-contrasena#token=...` | `POST /auth/contrasena/restablecer` |

- El token va en el fragmento de la URL (`#`), que el navegador no envía al servidor ni a Cloudflare. La interfaz lo lee, lo envía en el cuerpo, lo borra de la barra de direcciones (`history.replaceState`) y no lo guarda en el almacenamiento del navegador.
- Las páginas se sirven con `Referrer-Policy: no-referrer` para que el fragmento no se filtre a otros sitios.
- Los mensajes de correo y SMS construyen el enlace con el token en el fragmento; los adaptadores falsos de desarrollo y pruebas lo hacen igual, de modo que las pruebas de extremo a extremo ejercitan el mismo camino.
- Una prueba de integración comprueba que los registros del servidor no contienen tokens.

**Activación de una invitación para una persona que ya tiene cuenta**: el token por sí solo no basta. La persona debe estar autenticada con esa misma cuenta (contraseña y, si lo tiene activo, segundo factor) y el correo de la invitación debe coincidir con el correo verificado de la cuenta; si no, la activación se rechaza y queda en la auditoría. La consulta de la invitación indica si hace falta iniciar sesión (`requiereSesion`) o crear la cuenta (`requiereDatosPersonales`).

## Trazabilidad (principio VIII)

| Requerimientos de la propuesta | Requerimientos funcionales de la especificación | Componentes principales | Pruebas obligatorias |
|--------------------------------|-------------------------------------------------|-------------------------|----------------------|
| RF-34, RF-37 | FR-001 a FR-006 (FR-042 y FR-047 diferidos) | `Instituciones` (Domain, Application), middleware de resolución, R2 | Unitarias de subdominio, contraste y reservados; integración de alta, edición, desactivación y reactivación; Playwright del alta |
| RF-01 | FR-007 a FR-013, FR-038, FR-039 | `Registro`, `Cifrado`, `Mensajeria` | Unitarias de validación; integración de unicidad, verificación y envío doble simultáneo; Playwright del registro completo |
| RF-02, RF-38, RF-03 | FR-014 a FR-017 | `Casilla`, `aceptaciones` | Unitarias de aceptaciones; integración de casilla única y acceso solo del titular |
| RF-06 | FR-018 a FR-023 (parcial), FR-040, FR-043, FR-044 (parcial), FR-045 (FR-041 diferido) | `Autenticacion`, `Cuenta`, `sesiones` | Unitarias de bloqueo y códigos; integración de sesiones, revocación y restablecimientos; Playwright de segundo factor y recuperación de contraseña |
| RF-28 | FR-024 a FR-026, FR-044 (parcial) | Autorización por rol, perfiles | Integración de permisos por rol; prueba de la restricción de datos de dos superadministradores como mínimo |
| RF-29, RF-35 (parcial) | FR-027 a FR-032, FR-048 (FR-046 diferido) | `Administracion`, `ICalendarioInstitucional` | Unitarias de horarios y días inhábiles; integración de áreas, personal e invitaciones |
| RNF-04, RNF-12, RNF-13 | FR-033 a FR-037 | Filtros de EF Core, RLS, cifrado, auditoría, redacción de registros | Pruebas de aislamiento (aplicación y base de datos), de columnas cifradas, de registros sin datos personales; NetArchTest |
| RNF-14 | FR-037 y sección de tokens | `web/src/estilos`, componentes de sello y filete | Pruebas de contraste automatizadas; axe con Playwright |

Cada tarea de `tasks.md` citará su requerimiento y cada commit llevará el identificador de su tarea.

## Riesgos y decisiones abiertas

| Riesgo o decisión | Impacto | Tratamiento |
|-------------------|---------|-------------|
| Identity con campos cifrados y búsqueda por índice ciego (R-04) | Alto: bloquea registro e inicio de sesión | Prueba de concepto (T026) hecha: la variante con `ProtectPersonalData` se descartó y se adoptó el almacén propio sobre los componentes de Identity (R-04, P016); T027 aprobada con condiciones (P018) |
| Proveedores de correo y SMS sin tarifas verificadas (R-08) | Medio: costo y cobertura en Perú | Puertos permiten cambiar de proveedor; verificar tarifas antes de contratar. **P069**: correo con Resend (plan gratuito, dominio `mesadepartesvirtual.win`) y SMS con Twilio en cuenta de prueba; ambos se implementan en el despliegue (T099 a T102) y hasta entonces se usa el buzón de desarrollo. **P157 (enmienda 25 del módulo 2)**: se implementan para Render, por HTTP y sin SDK; la cuenta de prueba de Twilio puede no permitir textos libres y se comprueba en el panel (R-228 del módulo 2) |
| Worker como dependencia crítica y candado del origen (R-01) | Alto: seguridad y disponibilidad | Secreto de origen rotable, restricción de ingreso, comprobaciones de salud y alerta |
| Reinicio de variables de sesión en el grupo de conexiones (R-02) | Alto: fuga entre instituciones | Prueba de integración específica; alternativa de `SET LOCAL` por transacción |
| Plazos de conservación provisionales (R-21) | Medio: cumplimiento | Validar con asesoría legal antes de producción |
| Herramientas nuevas: k6 | Bajo | Aprobación explícita en su tarea; obligatorio en esta entrega (P019) |
| Plazo de entrega (alrededor del 6 de diciembre) frente al alcance del módulo | Alto | Alcance recortado por la enmienda 3; tareas opcionales y orden de recorte al final de `tasks.md`; las acciones [MANUAL] se hacen en paralelo al código |
| Un administrado sin aplicación ni códigos de recuperación (FR-023 diferido) | Medio | Restablecimiento por el administrador de la institución ante solicitud de la persona, con auditoría; el segundo factor es opcional para el administrado |

## Seguimiento de complejidad

La verificación de la constitución no tiene violaciones. Se registra la complejidad añadida que el módulo asume y por qué se acepta:

| Complejidad | Por qué es necesaria | Alternativa más simple descartada porque |
|-------------|----------------------|------------------------------------------|
| Doble aislamiento (filtros de EF Core y RLS) | Lo exige el principio II y su verificación con pruebas | Solo filtros: un olvido o un SQL directo expondría datos de otra institución |
| Worker como proxy de la API en el mismo origen | Cumple la clarificación de sesiones no compartidas entre subdominios sin CORS | API en `api.` con cookie compartida: rompe la clarificación y amplía el impacto de un fallo |
| Cifrado de sobre con claves por institución | Principio III y FR-034; limita el alcance de una fuga | Una clave global o solo cifrado de disco: no cumple el cifrado por campo |
| Personalización de Identity (almacén de usuarios propio, nombre de usuario como índice ciego y columnas propias cifradas; sin `ProtectPersonalData`) | Mantener los componentes probados de Identity (contraseña, bloqueo, TOTP, códigos) y cifrar datos personales fuera de Identity | Escribir autenticación propia: más riesgo de errores de seguridad |
| Bandeja de salida con Hangfire | Entrega confiable de códigos y avisos | Envío directo desde la solicitud: pierde mensajes ante fallos |
