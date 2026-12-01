---

description: "Lista de tareas del módulo 2: trámites TUPA, pagos y derivación de expedientes (cortes verticales, TDD)"
---

# Tareas: Módulo 2 — Trámites TUPA, pagos y derivación de expedientes

**Entrada**: documentos de diseño en `specs/002-tramites-pagos-derivacion/`

**Requisitos previos**: [plan.md](./plan.md), [spec.md](./spec.md) (FR-201 a FR-274, enmiendas 1 a 5), [research.md](./research.md) (R-201 a R-221), [data-model.md](./data-model.md), [contracts/openapi.yaml](./contracts/openapi.yaml), [quickstart.md](./quickstart.md), el lienzo versión 37 (pantallas 37 a 60, [docs/prototipos/README.md](../../docs/prototipos/README.md)) y la constitución v1.1.0.

**Alcance**: todas las historias P1 (1 a 9, 12 y 13) más, como corte **opcional**, la historia 10 (P2). La conciliación completa con contrastación (historia 11) queda fuera. **La entrega es el 11 de diciembre de 2026; el objetivo es tener todo listo el 9.**

**Pruebas (TDD)**: obligatorias por el principio V. En **cada corte**, las tareas marcadas **[PRUEBA]** se escriben **primero** y **deben fallar** antes de empezar la implementación; la tarea de implementación dice de qué pruebas depende. Si una prueba no falla antes de implementar, se revisa la prueba antes de continuar.

**Estado**: borrador para revisión. Ninguna tarea se ejecuta hasta que este documento esté aprobado (principio IX).

## Formato: `- [ ] T### [P] [Marca] [US#] Descripción`

- **T###**: identificador permanente y continuo de las tareas de implementación; el módulo 1 llegó a T178 (T000 a T178 ya existen en el historial de commits), así que el módulo 2 va de **T201 a T345**, igual que sus requerimientos empiezan en FR-201; las tareas que agregan las enmiendas durante la implementación siguen desde **T346** y llevan entre paréntesis el commit **P** que las aprobó. Una versión anterior de esta lista usaba T142 a T286 y chocaba con el módulo 1; se renumeró en el commit P110 y ninguna tarea cambió de contenido. Los commits del proceso (especificación, plan, tareas, enmiendas y cambios de contrato) usan el prefijo **P**, no T. Todo commit lleva su identificador y un mensaje en español, sin la palabra «push».
- **[P]**: se puede ejecutar en paralelo (archivos distintos y sin depender de tareas incompletas).
- **[PRUEBA]**: tarea de pruebas que se escribe antes de la implementación y debe fallar al principio.
- **[US#]**: historia del spec a la que pertenece (US1 a US10, US12, US13). Los fundamentos y el cierre no llevan historia.
- **[MANUAL]**: acción de la persona responsable fuera del código, con instrucciones; se hace **en paralelo** al código, que no depende de ella salvo donde se indica.
- **[RECORRIDO]**: punto de recorrido en el navegador al final de cada corte (con la guía de `quickstart.md` y las pantallas del lienzo); el corte no se da por terminado sin él.
- **[OPCIONAL]**: se puede recortar (ver «Orden de recorte»).
- **Ningún paquete nuevo**: el plan no propone paquetes (research R-216), así que **no hay tareas [APROBACIÓN]**. Si una tarea descubre que hace falta uno, se detiene, se propone con versión exacta, licencia y motivo, y se espera la aprobación (`CLAUDE.md`).
- **Cubre**: requerimientos que atiende. **Archivos**: rutas que crea o modifica (según la estructura de `plan.md`). **Depende de**: tareas que deben estar terminadas.
- **Citas de datos**: la tarea que implementa campos con restricciones cita `data-model.md` y la entidad y campo (`entidad.campo`) como definición canónica; no repite la restricción.
- **Reglas del proyecto** que valen para todas las tareas (`CLAUDE.md`): stack .NET 10, EF Core 10, PostgreSQL, Aspire 13, React + TypeScript + Vite; sin MediatR ni AutoMapper; capas (Domain sin dependencias, Application solo Domain, Infrastructure implementa interfaces, Api solo expone); toda consulta filtra por la institución activa; ninguna clave en el código; todo cambio de lógica de negocio con su prueba xUnit; la solución abre y compila en Visual Studio 2026; al terminar un bloque con las pruebas afectadas en verde, se publica solo con `tools/dev/Publicar.ps1`.

## Historias del módulo y cortes

| Corte | Historias | Prioridad | Tareas |
|-------|-----------|-----------|--------|
| Preparación y fundamentos | — | — | T201 a T216 |
| 1. Catálogo TUPA y horario | US1 | P1 | T217 a T236 |
| 2. Presentación | US2 | P1 | T237 a T257 |
| 3. Pago con Mercado Pago | US3 | P1 | T258 a T278 |
| 4. Bandejas, hoja de ruta, observación y subsanación | US4, US5, US9, US12 | P1 | T279 a T294 |
| 5. Firma y notificación en la casilla | US6, US7 | P1 | T295 a T306 |
| 6. Plazos, alertas y barrido | US8 | P1 | T307 a T318 |
| 7. Pagos por reembolsar | US13 | P1 | T319 a T330 |
| 8. Verificación pública (opcional) | US10 | P2 | T331 a T335 |
| Cierre | — | — | T336 a T345 |

**Total: 145 tareas** (Preparación 5, fundamentos 11, corte 1: 20, corte 2: 21, corte 3: 21, corte 4: 16, corte 5: 12, corte 6: 12, corte 7: 12, corte 8: 5, cierre 10).

---

## Fase 1: Preparación

**Propósito**: línea base, generación de tipos del segundo contrato, linter y reglas de arquitectura.

- [x] T201 Comprobar la línea base: el módulo 1 compila y sus pruebas unitarias, de integración y de arquitectura están en verde; `git status` limpio en la rama `002-tramites-pagos-derivacion`; registrar el resultado. Cubre: principio V. Archivos: ninguno (solo registro en el commit).
  - **Resultado (2026-12-01)**: `dotnet build MesaPartes.slnx` sin advertencias ni errores; Domain.Tests 220, Application.Tests 590 y Architecture.Tests 29, todas correctas; de integración se ejecutó la clase `HorarioYDiasTests` (23, correctas, con PostgreSQL real en Testcontainers) para confirmar que Docker y el ejecutor funcionan; el resto de la suite de integración la valida la integración continua. Comando de pruebas: `dotnet test --project tests/<proyecto> --no-build` (con `--filter-class "*Nombre"` para una parte).
- [x] T202 [P] Extender el script `api:generar` para generar los tipos de **ambos** contratos (`esquema.d.ts` del módulo 1 y `esquema-modulo2.d.ts` del módulo 2) y comprobar que compila. Cubre: R-217. Archivos: `web/package.json`, `web/src/api/esquema-modulo2.d.ts`. Depende de T201.
- [x] T203 [P] Extender el linter de OpenAPI de la integración continua al segundo contrato, con la regla que impide datos personales y tokens en rutas y consulta (excepción documentada: el parámetro `data.id` del webhook, que es un identificador de pago). Cubre: RNF-12, plan («Validación del contrato»). Archivos: `.github/workflows/ci.yml` y la configuración del linter del módulo 1. Depende de T201.
- [x] T204 [P] [PRUEBA] Reglas de arquitectura 7 y 10 del plan: (7) Application del módulo 1 no referencia tipos del módulo 2; (10) toda entidad con `institucion_id` implementa `IPerteneceAInstitucion` y tiene filtro global, y las tablas de solo inserción no exponen operaciones de actualización. Incluir un caso que provoque a propósito la violación para comprobar que la regla la detecta. Cubre: RNF-18, RNF-24, principio VI. Archivos: `tests/MesaPartes.Architecture.Tests/ReglasDelModuloDosTests.cs`. Depende de T201.
- [x] T205 [P] Crear la sección del módulo 2 en la matriz de trazabilidad (requerimientos FR-201 a FR-274 y RNF-18 a RNF-26 hacia tareas, pruebas y commits), vacía de commits por ahora. Cubre: principio VIII. Archivos: `docs/trazabilidad.md`. Depende de T201.

---

## Fase 2: Fundamentos (bloquean todos los cortes)

**Propósito**: piezas que usan varios cortes: dinero, calculadora de plazos, catálogos de auditoría y errores, autorización por rol, ayudas de persistencia y la prueba estructural de aislamiento.

- [x] T206 [P] [PRUEBA] Pruebas unitarias del valor `Dinero` (soles con dos decimales, no negativo, redondeo prohibido, formato `30.00`, igualdad exacta de decimales para comparar con el monto de Mercado Pago). Cubre: FR-203, FR-217, FR-219. Archivos: `tests/MesaPartes.Domain.Tests/Compartido/DineroTests.cs`.
- [x] T207 [P] [PRUEBA] Pruebas unitarias de `CalculadoraDePlazos` con calendarios armados en memoria y un `IReloj` fijo: dentro del horario; viernes a las 18:00; refrigerio entre tramos; día inhábil en medio (ejemplo del plazo de 5 días con el 8 de diciembre inhábil que vence el 9 a las 17:00); día cero no contado; vencimiento al cierre del último tramo; `por_vencer_desde`; suspensión con días restantes completos y reanudación; plazo de subsanación de 2 días hábiles; cinco días hábiles de la notificación. Cubre: FR-241 a FR-243, FR-256, SC-206, R-208. Archivos: `tests/MesaPartes.Domain.Tests/Plazos/CalculadoraDePlazosTests.cs`.
- [x] T208 Implementar `Dinero` en Domain. Cubre: FR-203, FR-217. Archivos: `src/MesaPartes.Domain/Compartido/Dinero.cs`. Depende de T206.
- [x] T209 Implementar `CalculadoraDePlazos` y `Suspension` en Domain (función pura sobre `ICalendarioInstitucional` y `IReloj` del módulo 1, sin acceso a datos). Cubre: FR-241 a FR-243, FR-256, R-208. Archivos: `src/MesaPartes.Domain/Plazos/CalculadoraDePlazos.cs`, `src/MesaPartes.Domain/Plazos/Suspension.cs`. Depende de T207.
- [x] T210 [P] [PRUEBA] Pruebas del catálogo de acciones de auditoría del módulo 2 (cada acción del catálogo de `data-model.md` existe, con el formato `entidad.accion`) y de los códigos de error del contrato (cada `codigo` de `Problema` tiene su mensaje en español sin datos personales ni términos técnicos). Cubre: RNF-16, FR-252. Archivos: `tests/MesaPartes.Application.Tests/Auditoria/CatalogoDelModuloDosTests.cs`, `tests/MesaPartes.Api.IntegrationTests/Errores/CodigosDelModuloDosTests.cs`.
  - **Notas de implementación (corrección tras P112)**: el catálogo de pruebas pasa de 19 a 20 códigos con `tramite_duplicado` (`409`), que además debe decir qué hacer («Elija otro nombre»). Vista en rojo (2 de 5) antes de mover el error a `ErroresDelModuloDos.TramiteDuplicado`, que ahora es la única fuente y la usa `GestionDeTramites`. Se regeneraron los tipos de la web (`npm run api:generar`; el contrato del módulo 2 trae también la enmienda P111 de la API de Orders, sin cambios de tipos usados) y se corrigió la cuenta en `web/src/api/errores.modulo2.test.ts`. En verde: 5 de códigos, 32 de integración y 38 de Application de trámites, 222 web de errores y `tsc` sin errores.
- [x] T211 Agregar al catálogo de auditoría las acciones del módulo 2 y los códigos de error con sus mensajes en español y el mapeo a los estados HTTP del contrato (`ManejoDeErrores`, RFC 9457). Cubre: RNF-16, FR-252. Archivos: `src/MesaPartes.Domain/Auditoria/`, `src/MesaPartes.Application/Recursos/`, `src/MesaPartes.Api/Middleware/`. Depende de T210.
- [x] T212 [P] [PRUEBA] Pruebas de integración de las políticas de autorización: solo mesa de partes, responsable de área, director y administrador de la institución (según el endpoint) y solo administrados con casilla activa para presentar; el superadministrador no accede a nada del módulo. Cubre: FR-025, FR-026 (módulo 1), FR-237. Archivos: `tests/MesaPartes.Api.IntegrationTests/Autorizacion/PoliticasDelModuloDosTests.cs`.
- [x] T213 Implementar las políticas de autorización del módulo 2 (`MesaDePartes`, `ResponsableDeArea`, `Director`, `PersonalDeGestion`, `AdministradoConCasilla`, `AdministradorDeInstitucion`). Cubre: FR-025, FR-237. Archivos: `src/MesaPartes.Api/Configuracion/Autorizacion.cs`. Depende de T212.
- [x] T214 [P] [PRUEBA] Pruebas de integración (PostgreSQL real) del ayudante de migraciones de tablas **de solo inserción** (`mpv_app` puede `INSERT` y `SELECT`, pero `UPDATE` y `DELETE` fallan) y del ayudante que crea una política RLS con `FORCE ROW LEVEL SECURITY` y falla cerrada sin variable. Cubre: RNF-18, RNF-25, FR-230. Archivos: `tests/MesaPartes.Api.IntegrationTests/Persistencia/AyudantesDeMigracionTests.cs`.
- [x] T215 Implementar los ayudantes de migración de tablas con RLS y de solo inserción, y la configuración base del modelo del módulo 2 (hook en el `DbContext`, interfaz `IPerteneceAInstitucion`). Cubre: RNF-18, RNF-25. Archivos: `src/MesaPartes.Infrastructure/Persistencia/ModuloDosModelo.cs`, `src/MesaPartes.Infrastructure/Persistencia/Migraciones/Ayudantes.cs`. Depende de T214.
- [x] T216 [P] [PRUEBA] Extender la prueba estructural de aislamiento del módulo 1 para que descubra automáticamente las entidades de ambos módulos y exija filtro global y política RLS en cada una (debe fallar en cuanto exista una entidad sin ellos). Cubre: RNF-18, SC-207. Archivos: `tests/MesaPartes.Api.IntegrationTests/Aislamiento/AislamientoEstructuralTests.cs`.

---

## Corte 1: Catálogo TUPA, semilla y horario con trámites activos (US1, P1)

**Meta**: el administrador de la institución crea y gestiona su catálogo, el público lo ve sin sesión con su rótulo («TUPA» o «Tarifario»), la semilla de demostración lo carga y el horario no se puede vaciar con trámites activos.

**Prueba independiente**: crear un trámite con requisitos y ruta, verlo en la portada sin sesión, desactivarlo, y comprobar que vaciar el horario con trámites activos devuelve el 409 con la lista.

### Pruebas del corte 1 (escribirlas primero; deben fallar)

- [x] T217 [P] [PRUEBA] [US1] Pruebas unitarias de Domain: `Tramite` (nombre, descripción, costo con `Dinero`, plazo, área), `Requisito` (texto, modalidad, condición `siempre` o `representante_no_padre_madre`), `PasoDeRuta` (orden, acción), al menos un requisito y un paso, y que activar exige horario (`horario_requerido`). Cita de datos: `data-model.md` `tramites.*`, `requisitos_tramite.*`, `pasos_ruta.*`. Cubre: FR-201 a FR-204, FR-253, FR-260. Archivos: `tests/MesaPartes.Domain.Tests/Tramites/TramiteTests.cs`.
- [x] T218 [P] [PRUEBA] [US1] Pruebas unitarias del `DetectorDeMencionDeDni` (texto o nombre de documento que mencionan «DNI», «D.N.I.», «documento nacional de identidad» o «copia del DNI» devuelven la advertencia `requisito_menciona_dni`; textos sin mención no). Cubre: FR-271. Archivos: `tests/MesaPartes.Domain.Tests/Tramites/DetectorDeMencionDeDniTests.cs`.
- [x] T219 [P] [PRUEBA] [US1] Pruebas unitarias de Application: crear y editar trámite (los cambios rigen solo para expedientes nuevos), activar sin horario rechazado, desactivar, catálogo público solo con trámites activos y el rótulo según el tipo de institución, y semilla idempotente (cinco trámites con costos S/ 15, S/ 30, gratuito, S/ 20 y S/ 20, requisitos sin copia del DNI, carta poder condicional, y horario de demostración solo si faltaba). Cubre: FR-201 a FR-206, FR-260, FR-271, FR-274. Archivos: `tests/MesaPartes.Application.Tests/Tramites/`.
- [x] T220 [P] [PRUEBA] [US1] Pruebas de integración (PostgreSQL real) de los endpoints `listarTramitesPublicos`, `obtenerTramitePublico` (sin sesión, solo activos, sin la ruta interna, sin trámites de otra institución), `crearTramite`, `editarTramite`, `activarTramite`, `desactivarTramite`, `cargarTupaDeEjemplo`, `obtenerConfiguracionDeTramites` y `actualizarConfiguracionDeTramites`, con permisos por rol, `409` por nombre duplicado, `422` de validación y la respuesta con `advertencias`. Cubre: FR-201 a FR-206, FR-205. Archivos: `tests/MesaPartes.Api.IntegrationTests/Tramites/`.
- [x] T221 [P] [PRUEBA] [US1] Pruebas de aislamiento (filtro, `IgnoreQueryFilters` con RLS, SQL directo, variable ausente) de `tramites`, `requisitos_tramite`, `pasos_ruta` y `configuracion_tramites`. Cubre: RNF-18, SC-207. Archivos: `tests/MesaPartes.Api.IntegrationTests/Aislamiento/TramitesAislamientoTests.cs`.
- [x] T222 [P] [PRUEBA] [US1] Pruebas de integración de FR-264: `409 horario_con_tramites_activos` con la lista (hasta 20) y el total, sin cambios y con la auditoría `horario.actualizacion_rechazada`; el horario se puede vaciar cuando no queda ningún trámite activo; la lista no incluye trámites de otra institución; la carrera entre activar un trámite y vaciar el horario termina de forma consistente (bloqueo consultivo). Cubre: FR-264, FR-260, R-215. Archivos: `tests/MesaPartes.Api.IntegrationTests/Horario/HorarioConTramitesActivosTests.cs`.
- [x] T223 [P] [PRUEBA] [US1] Pruebas de interfaz (Vitest y Testing Library) de las pantallas 37, 38, 49, 50 y 26: estados vacío, cargando, error y éxito; rótulo «TUPA» o «Tarifario»; formulario con errores, `sinRequisitos` y advertencia de DNI que **no** bloquea el guardado; mensaje del 409 con la lista de trámites. Cubre: FR-205, FR-203, FR-264, FR-271, FR-274, RNF-16. Archivos: `web/src/areas/administrado/tramites/*.test.tsx`, `web/src/areas/institucion/tupa/*.test.tsx`.

### Implementación del corte 1

- [x] T224 [US1] Implementar en Domain `Tramite`, `Requisito`, `PasoDeRuta` y sus reglas. Cita de datos: `data-model.md` `tramites.*`, `requisitos_tramite.*`, `pasos_ruta.*`. Cubre: FR-201 a FR-204, FR-253. Archivos: `src/MesaPartes.Domain/Tramites/`. Depende de T208, T217.
- [x] T225 [P] [US1] Implementar el `DetectorDeMencionDeDni`. Cubre: FR-271. Archivos: `src/MesaPartes.Domain/Tramites/DetectorDeMencionDeDni.cs`. Depende de T218.
- [x] T226 [US1] **Enmienda cruzada**: declarar en Application del módulo 1 el puerto `IConsultaDeTramitesActivos` (implementación por defecto: lista vacía) y agregar en el caso de uso `ActualizarHorario` la rama que, si el horario nuevo no tiene tramos, consulta el puerto, toma el bloqueo consultivo por institución y rechaza con `horario_con_tramites_activos` (lista y total) y la auditoría `horario.actualizacion_rechazada`. Cubre: FR-264, R-215. Archivos: `src/MesaPartes.Application/Administracion/`, `src/MesaPartes.Application/Puertos/IConsultaDeTramitesActivos.cs`. Depende de T211, T222.
- [x] T227 [US1] Implementar en Application los casos de uso de trámites (catálogo público, administración, activar y desactivar con la comprobación de horario, configuración de trámites) con validadores de FluentValidation, la advertencia de DNI y la auditoría. Cubre: FR-201 a FR-206, FR-260, FR-271, FR-274. Archivos: `src/MesaPartes.Application/Tramites/`. Depende de T224, T225, T219.
- [x] T228 [US1] Implementar en Infrastructure la persistencia de `tramites`, `requisitos_tramite`, `pasos_ruta` y `configuracion_tramites` (configuración de EF, migración con RLS forzada, índice único `lower(nombre)` por institución y claves foráneas compuestas con `institucion_id`), la implementación real de `IConsultaDeTramitesActivos` y el bloqueo consultivo compartido con la activación de un trámite. Cita de datos: `data-model.md` `tramites.*`. Cubre: FR-201 a FR-204, FR-264, RNF-18. Archivos: `src/MesaPartes.Infrastructure/Persistencia/Tramites/`, `src/MesaPartes.Infrastructure/Persistencia/Migraciones/`. Depende de T215, T224, T226.
- [x] T229 [US1] Implementar en Api los controladores `Tramites` (público, sin sesión) y `AdminTramites`, y el mapeo del `409` de `actualizarHorarioConTramites` con `tramitesActivos`. Cubre: FR-205, FR-201, FR-264. Archivos: `src/MesaPartes.Api/Controladores/TramitesController.cs`, `src/MesaPartes.Api/Controladores/AdminTramitesController.cs`, `src/MesaPartes.Api/Controladores/AdministracionController.cs`. Depende de T213, T227, T228, T220.
- [x] T230 [US1] Implementar la semilla de demostración: cinco trámites (constancia de estudios, certificado de estudios, constancia de matrícula, traslado y duplicado de libreta de notas) con costos, plazos, requisitos (la carta poder simple como requisito condicional y ninguno que pida copia del DNI) y ruta; crea las áreas faltantes y un horario de demostración (lunes a viernes, 8:00 a 13:00 y 14:00 a 17:00) solo si la institución no tiene uno; idempotente. Cubre: FR-206, FR-270, FR-271. Archivos: `src/MesaPartes.Application/Tramites/CargarTupaDeEjemplo.cs`, `src/MesaPartes.Infrastructure/Persistencia/Tramites/DatosDeEjemplo.cs`. Depende de T227, T228.
- [x] T231 [P] [US1] Regenerar el cliente de la API (`openapi-fetch` y TanStack Query) con los endpoints de trámites y escribir los hooks `useTramitesPublicos`, `useTramitesAdmin` y `useConfiguracionDeTramites`. Cubre: R-217. Archivos: `web/src/api/`. Depende de T202, T229.
- [x] T232 [US1] Implementar las pantallas 37 (catálogo público) y 38 (detalle del trámite) con los estados del lienzo. Cubre: FR-205, RNF-14, RNF-16. Archivos: `web/src/areas/administrado/tramites/`. Depende de T223, T231 (el rótulo lo aporta T235, que se integra al terminar esta pantalla).
- [x] T233 [US1] Implementar las pantallas 49 (lista de trámites) y 50 (formulario con requisitos, condición «Se pide», ruta sugerida y advertencia de DNI no bloqueante) y el menú de administración unificado de ocho secciones (Áreas, Personal, Horario de atención, Días inhábiles, Trámites (TUPA), Pagos en línea, Auditoría y Mi cuenta) en el diseño del panel. Cubre: FR-201 a FR-206, FR-260, FR-271, RNF-14. Archivos: `web/src/areas/institucion/tupa/`, `web/src/areas/institucion/DisenoDelPanel.tsx`. Depende de T223, T231.
- [x] T234 [US1] Actualizar la pantalla 26 (horario) con el mensaje de `horario_con_tramites_activos` y el enlace a Trámites, y el enlace «Ver trámites» de la portada (pantalla 9) hacia la pantalla 37. Cubre: FR-264, RNF-16. Archivos: `web/src/areas/institucion/horario/`, `web/src/areas/comun/portada/`. Depende de T223, T231.
- [x] T235 [US1] Resolver el rótulo del catálogo según el tipo de institución («TUPA» en públicas y «Tarifario» en privadas), comprobando que `GET /institucion/actual` ya entrega el tipo y agregándolo al contrato del módulo 1 si falta (commit **P** aparte para el cambio de contrato). Cubre: FR-274, R-220. Archivos: `web/src/areas/comun/rotulo.ts`, `src/MesaPartes.Api/Controladores/InstitucionController.cs`. Depende de T223.
- [ ] T236 [US1] [RECORRIDO] Recorrido en el navegador del corte 1 con la guía del `quickstart.md` (secciones 2, 3 pasos 1 y 7): cargar el TUPA de ejemplo, ver el catálogo sin sesión en una institución pública y en una privada, crear, editar, activar y desactivar un trámite, ver la advertencia de DNI, intentar activar sin horario y vaciar el horario con trámites activos. Cubre: SC-201 (parcial), SC-207. Depende de T229 a T235.

**Punto de control del corte 1**: pruebas del corte en verde; cobertura de las dos puertas sin bajar del 90 %; recorrido hecho.

---

## Corte 2: Presentación del trámite (US2, P1)

**Meta**: el administrado presenta un trámite para sí mismo o en representación de un estudiante, adjunta documentos validados y cifrados, declara y envía; recibe su número `AAAA-NNNNNN` y su constancia de presentación.

**Prueba independiente**: presentar un trámite gratuito y uno con costo, comprobar el número, la constancia y el estado (`en_revision` o `pendiente_pago`); probar archivos inválidos, envío doble y presentaciones simultáneas.

### Pruebas del corte 2 (escribirlas primero; deben fallar)

- [ ] T237 [P] [PRUEBA] [US2] Pruebas unitarias de Domain `Documentos`: firma de bytes de PDF, JPEG y PNG (extensión que miente, archivo vacío o de otro tipo rechazados), límites de 5 MB por archivo, 10 archivos y 20 MB por expediente, y huella SHA-256. Cita de datos: `data-model.md` `adjuntos.*`. Cubre: FR-209, FR-214. Archivos: `tests/MesaPartes.Domain.Tests/Documentos/`.
- [ ] T238 [P] [PRUEBA] [US2] Pruebas unitarias de Domain `Expedientes` (parte de presentación): formato del número, `Beneficiario` (DNI de 8 dígitos, distinto del solicitante en una representación, grado o año de egreso según la situación, relación), requisitos que corresponden según la relación (la carta poder solo para apoderado), copia congelada del trámite y estado inicial según el costo. Cita de datos: `data-model.md` `expedientes.*`, `beneficiarios.*`, `borradores_presentacion.*`. Cubre: FR-207, FR-210, FR-213, FR-253, FR-268 a FR-270, FR-273. Archivos: `tests/MesaPartes.Domain.Tests/Expedientes/`.
- [ ] T239 [P] [PRUEBA] [US2] Pruebas unitarias de Domain `Constancias`: código de 12 caracteres del alfabeto de Crockford en grupos de cuatro, no secuencial, contenido canónico y huella SHA-256 estable. Cita de datos: `data-model.md` `constancias.*`. Cubre: FR-211, FR-244, R-206. Archivos: `tests/MesaPartes.Domain.Tests/Constancias/`.
- [ ] T240 [P] [PRUEBA] [US2] Pruebas unitarias de Application `Presentacion`: crear borrador (para sí mismo y en representación, errores de beneficiario), subir adjunto, enviar de forma idempotente, institución desactivada, institución sin horario, trámite retirado, declaración requerida, gratuito a `en_revision` con el plazo corriendo y con costo a `pendiente_pago` sin plazo. Cubre: FR-207 a FR-215, FR-260, FR-261, FR-268 a FR-273. Archivos: `tests/MesaPartes.Application.Tests/Presentacion/`.
- [ ] T241 [P] [PRUEBA] [US2] Pruebas de integración de los endpoints `crearBorrador`, `obtenerBorrador`, `subirAdjuntoDeBorrador`, `quitarAdjuntoDeBorrador`, `enviarBorrador` (con `Idempotency-Key`), `descargarAdjunto`: `413`, `415` y límite de archivos; el objeto guardado en el almacén falso **no contiene el texto en claro** y no descifra con otro identificador (AAD); descarga solo del solicitante y del personal con acceso. Cubre: FR-209, FR-212, FR-214. Archivos: `tests/MesaPartes.Api.IntegrationTests/Presentacion/`.
- [ ] T242 [P] [PRUEBA] [US2] Pruebas de integración del número de expediente: 50 presentaciones concurrentes de una institución producen los números 1 a 50 sin huecos ni duplicados; dos instituciones empiezan ambas en `2026-000001`; el cambio de año en `America/Lima`; una transacción forzada a fallar no consume número; el reintento con la misma clave devuelve el mismo expediente. Cubre: FR-210, FR-212, R-204. Archivos: `tests/MesaPartes.Api.IntegrationTests/Presentacion/NumeroDeExpedienteTests.cs`.
- [ ] T243 [P] [PRUEBA] [US2] Pruebas de aislamiento de `borradores_presentacion`, `expedientes`, `beneficiarios`, `adjuntos`, `movimientos`, `contadores_expediente` y `constancias`. Cubre: RNF-18, SC-207. Archivos: `tests/MesaPartes.Api.IntegrationTests/Aislamiento/PresentacionAislamientoTests.cs`.
- [ ] T244 [P] [PRUEBA] [US2] Pruebas de integración de `listarMisExpedientes`, `obtenerMiExpediente`, `listarConstancias` y `obtenerConstancia`: resumen de estado sin comentarios internos ni nombres del personal, expediente de otro administrado o de otra institución `404`, constancia sin datos personales. Cubre: FR-215, FR-233, FR-244. Archivos: `tests/MesaPartes.Api.IntegrationTests/Expedientes/`.
- [ ] T245 [P] [PRUEBA] [US2] Pruebas de interfaz de las pantallas 60, 39, 40, 44, 45 y 48: todos los estados del lienzo, carta poder solo con apoderado, errores de archivo con el foco en el mensaje, constancia con la hoja de estilos de impresión. Cubre: FR-207 a FR-215, FR-244, RNF-16, RNF-23. Archivos: `web/src/areas/administrado/presentacion/*.test.tsx`, `web/src/areas/administrado/expedientes/*.test.tsx`.
- [ ] T246 [P] [PRUEBA] [US2] Prueba extremo a extremo de Playwright (flujo crítico «presentar un trámite») con axe: presentar para sí mismo, en representación como madre (sin documentos) y como apoderado (con carta poder), con archivo inválido y envío doble. Cubre: principio V, SC-201. Archivos: `e2e/presentar-tramite.spec.ts`.

### Implementación del corte 2

- [ ] T247 [P] [US2] Implementar en Domain `Documentos` (firma de bytes, límites, huella). Cubre: FR-209. Archivos: `src/MesaPartes.Domain/Documentos/`. Depende de T237.
- [ ] T248 [US2] Implementar en Domain `Expedientes` (expediente, estados de presentación, beneficiario, copia congelada, movimiento `presentado`) y `Constancias` (código y contenido canónico). Cita de datos: `data-model.md` `expedientes.*`, `beneficiarios.*`, `constancias.*`. Cubre: FR-207, FR-210, FR-211, FR-253, FR-268 a FR-273. Archivos: `src/MesaPartes.Domain/Expedientes/`, `src/MesaPartes.Domain/Constancias/`. Depende de T209, T238, T239, T224.
- [ ] T249 [US2] Implementar en Application los puertos `IAlmacenDeDocumentos` e `IGeneradorDeCodigos` y los casos de uso de `Presentacion` (borrador, adjuntos, envío transaccional con el contador y la clave de solicitud, constancia de presentación, mensajes de la bandeja de salida) y de `Expedientes` (mis expedientes, seguimiento, constancias). Cubre: FR-207 a FR-215, FR-244. Archivos: `src/MesaPartes.Application/Presentacion/`, `src/MesaPartes.Application/Expedientes/`, `src/MesaPartes.Application/Puertos/`. Depende de T247, T248, T240.
- [ ] T250 [US2] Implementar en Infrastructure `AlmacenDeDocumentosLocal` (carpeta `.dev-datos/documentos`, cifrado AES-256-GCM con `IProtectorDeDatos` y datos asociados `institucion|adjuntos|contenido|id`, igual que los logotipos del módulo 1; es el que usan el desarrollo y los recorridos), `AlmacenDeDocumentosEnMemoria` para pruebas y `AlmacenDeDocumentosR2` (bucket privado, mismo cifrado, sin URL firmadas, que se prueba con un cliente S3 falso y se verifica de verdad en el despliegue); la elección entre local y R2 es de configuración. Cubre: FR-214, R-205. Archivos: `src/MesaPartes.Infrastructure/Almacenamiento/`. Depende de T249, T241.
- [ ] T251 [US2] Implementar en Infrastructure la persistencia de `borradores_presentacion`, `expedientes`, `beneficiarios`, `adjuntos`, `movimientos` (solo inserción), `contadores_expediente` y `constancias` (solo inserción) con migración, RLS forzada, índices y la sentencia del contador `INSERT ... ON CONFLICT DO UPDATE RETURNING`. Cita de datos: `data-model.md` `expedientes.*`, `adjuntos.*`, `contadores_expediente.*`. Cubre: FR-210, FR-212, FR-230, RNF-18, R-204. Archivos: `src/MesaPartes.Infrastructure/Persistencia/Expedientes/`, `src/MesaPartes.Infrastructure/Persistencia/Migraciones/`. Depende de T215, T248, T242, T243.
- [ ] T252 [US2] Implementar en Api los controladores `Presentaciones` (borrador, adjuntos multipart con límite de cuerpo, envío con `Idempotency-Key`), `Expedientes` (mis expedientes, seguimiento, descarga, constancias) y el mapeo de errores. Cubre: FR-207 a FR-215. Archivos: `src/MesaPartes.Api/Controladores/PresentacionesController.cs`, `src/MesaPartes.Api/Controladores/ExpedientesController.cs`. Depende de T213, T249, T250, T251, T241, T244.
- [ ] T253 [MANUAL] [US2] **(fase de despliegue; no bloquea ningún corte)** Crear en Cloudflare R2 el bucket **privado** `mpv-documentos` (sin dominio público ni acceso anónimo) y las credenciales de acceso, y guardarlas en User Secrets del proyecto de la API (`Documentos:R2:*`); en producción, en Key Vault. Instrucciones: (1) panel de Cloudflare, R2, crear bucket; (2) crear un token de API de R2 con permiso de lectura y escritura solo sobre ese bucket; (3) `dotnet user-secrets set` con los valores; (4) no escribir ninguna clave en el repositorio. En desarrollo, pruebas y recorridos se usan el almacén local cifrado y el de memoria, así que esta tarea solo hace falta al desplegar (junto con T137 y T138 del módulo 1) y para verificar el adaptador de R2 con credenciales reales. Cubre: R-205, principio III. Archivos: ninguno.
- [ ] T254 [US2] Ampliar `GET /casilla` del módulo 1 para que los contadores de solicitudes, notificaciones y documentos dejen de ser cero (consulta con el filtro global de institución y solo del titular) y actualizar su contrato con un commit **P** aparte. Cubre: FR-016 (módulo 1), FR-212, R-212. Archivos: `src/MesaPartes.Application/Casilla/`, `src/MesaPartes.Api/Controladores/CasillaController.cs`. Depende de T251.
- [ ] T255 [US2] Implementar las pantallas 60 (¿para quién?), 39 (adjuntar, con la subida con progreso por `XMLHttpRequest`) y 40 (declarar y enviar, con los bloqueos de horario, trámite retirado e institución desactivada, que reutiliza la pantalla 12). Cubre: FR-207 a FR-209, FR-261, FR-268 a FR-270, RNF-16. Archivos: `web/src/areas/administrado/presentacion/`. Depende de T245, T252.
- [ ] T256 [US2] Implementar las pantallas 44 (casilla con solicitudes, avisos y documentos), 45 (seguimiento) y 48 (constancia imprimible con `@media print` en A4). Cubre: FR-215, FR-233, FR-244, R-206. Archivos: `web/src/areas/administrado/expedientes/`, `web/src/estilos/impresion.css`. Depende de T245, T252, T254.
- [ ] T257 [US2] [RECORRIDO] Recorrido en el navegador del corte 2 (guía del `quickstart.md`, sección 3, pasos 2 a 4): presentar en los tres modos, subir archivos válidos e inválidos, enviar con doble clic, ver el número, la constancia y la casilla; imprimir la constancia. Cubre: SC-201, FR-244. Depende de T246, T252 a T256.

**Punto de control del corte 2**: pruebas en verde, flujo crítico «presentar» en Playwright en verde, cobertura sin bajar del 90 %, recorrido hecho.

---

## Corte 3: Pago con Mercado Pago (US3, P1)

**Meta**: el administrado paga un expediente con costo en la página de Mercado Pago (tarjeta o Yape); el pago solo se confirma por webhook firmado con consulta al proveedor, de forma idempotente; el expediente pasa a revisión y se emite el comprobante.

**Prueba independiente**: con el simulador, pagar y aprobar, rechazar y reintentar, repetir el mismo webhook 10 veces y comprobar un solo efecto; con credenciales de prueba, repetirlo contra Mercado Pago real.

### Pruebas del corte 3 (escribirlas primero; deben fallar)

- [ ] T258 [P] [PRUEBA] [US3] Pruebas unitarias de Domain `Pagos`: validación de `x-signature` (plantilla con y sin `x-request-id`, `data.id` alfanumérico en minúsculas, comparación en tiempo constante, tolerancia de ±5 minutos y unidad de `ts` en segundos o milisegundos), traducción de los estados de Mercado Pago a los cuatro del spec (más `charged_back` con `requiere_revision`), transiciones del pago, formato de `external_reference` (`p` más el UUID del intento sin guiones, 33 caracteres), y la traducción de los estados de la **orden** de Mercado Pago (R-222: `processed/accredited` aprobado, `failed` y `canceled` rechazado, `created`, `action_required` y `processing` pendiente, `refunded` reembolsado, `partially_refunded` con `requiere_revision`, y un estado desconocido pendiente con `requiere_revision`). Cita de datos: `data-model.md` `pagos.*`, `eventos_pago.*`. Cubre: FR-216 a FR-222, R-201, R-202. Archivos: `tests/MesaPartes.Domain.Tests/Pagos/`.
- [ ] T259 [P] [PRUEBA] [US3] Pruebas unitarias de Application `Pagos`: iniciar pago con el monto del costo congelado e **ignorando** cualquier monto, moneda o trámite del cliente; sin credenciales `pagos_no_habilitados`; `pago_no_pendiente`; orden con `external_reference` y sin datos personales; procesar la notificación de la orden (consulta de la orden, coincidencia de referencia, `total_amount` y `currency`, transición condicionada, efectos solo si cambió una fila); guardar credenciales con verificación del token (`site_id` de Perú) y sin devolverlas jamás. Cubre: FR-216 a FR-225, FR-223. Archivos: `tests/MesaPartes.Application.Tests/Pagos/`.
- [ ] T260 [P] [PRUEBA] [US3] Prueba del contrato y regla de arquitectura 9: el esquema de `iniciarPago` no tiene propiedades de monto, moneda ni trámite; ningún tipo fuera de `Infrastructure.Pagos` llama a la API de Mercado Pago; ningún DTO de creación de pago tiene monto. Cubre: FR-217, principio IV. Archivos: `tests/MesaPartes.Architecture.Tests/ReglasDePagosTests.cs`, `tests/MesaPartes.Api.IntegrationTests/Contrato/PagoSinMontoTests.cs`.
- [ ] T261 [P] [PRUEBA] [US3] Pruebas de integración del webhook `recibirNotificacionDeMercadoPago` con el firmador de pruebas: firma válida aprueba; firma ausente, inválida o con `ts` antiguo `401` sin cambios y con `pago.webhook_rechazado`; referencia, monto o moneda distintos `discrepancia` sin aprobar; API de Mercado Pago caída `503` sin cambios; evento de otro tipo o de referencia desconocida `200` sin revelar nada; la redirección del navegador no cambia nada. Cubre: FR-219, FR-220, FR-254, SC-202, SC-204. Archivos: `tests/MesaPartes.Api.IntegrationTests/Pagos/WebhookTests.cs`.
- [ ] T262 [P] [PRUEBA] [US3] Pruebas de integración de idempotencia y casos límite del pago: el **mismo webhook 10 veces, también en paralelo**, deja un pago aprobado, un cambio de estado, un comprobante y un conjunto de avisos; un segundo pago aprobado del mismo expediente queda con `requiere_reembolso`; un pago de un expediente archivado se registra sin reabrirlo; la institución desactivada procesa los webhooks pero no crea pagos nuevos; la firma de **otra** institución es rechazada. Cubre: FR-221, FR-258, FR-261, SC-203. Archivos: `tests/MesaPartes.Api.IntegrationTests/Pagos/IdempotenciaDePagosTests.cs`.
- [ ] T263 [P] [PRUEBA] [US3] Pruebas de integración de credenciales y aislamiento: `guardarCredencialesDePago` y `obtenerEstadoDeCredencialesDePago` (cifradas en la base, nunca devueltas, solo el administrador de la institución, auditoría sin valores) y aislamiento de `pagos`, `eventos_pago` y `credenciales_pago`. Cubre: FR-223, RNF-18, RNF-19, SC-207. Archivos: `tests/MesaPartes.Api.IntegrationTests/Pagos/CredencialesTests.cs`, `tests/MesaPartes.Api.IntegrationTests/Aislamiento/PagosAislamientoTests.cs`.
- [ ] T264 [P] [PRUEBA] [US3] Pruebas del simulador fuera de producción (regla de arquitectura 8): con `MercadoPago:Modo = Simulado` en un entorno distinto de `Development` y `Testing` la aplicación **no arranca**; las rutas `/dev/mercadopago/*` responden `404` fuera de esos entornos; el endpoint real rechaza todo mensaje sin firma válida; el simulador no es alcanzable desde el registro de producción. Cubre: FR-262, R-210. Archivos: `tests/MesaPartes.Architecture.Tests/SimuladorFueraDeProduccionTests.cs`, `tests/MesaPartes.Api.IntegrationTests/Pagos/SimuladorTests.cs`.
- [ ] T265 [P] [PRUEBA] [US3] Prueba de registros: revisar los registros y trazas de todos los escenarios de pago en busca de tokens, secretos, cuerpos del webhook, datos de tarjeta, DNI y nombres de prueba. Cubre: FR-255, RNF-19, SC-204, SC-007. Archivos: `tests/MesaPartes.Api.IntegrationTests/Pagos/RegistrosSinDatosTests.cs`.
- [ ] T266 [P] [PRUEBA] [US3] Pruebas de interfaz de las pantallas 41, 42, 43 y 51 (credenciales): estados del lienzo, el texto «Puede pagar con tarjeta o Yape», el aviso de no devolución automática antes del botón, el retorno de Mercado Pago que solo consulta el estado guardado, `CampoDeContrasena` con mostrar y ocultar por campo y sin guardar nada en el almacenamiento del navegador. Cubre: FR-216, FR-220, FR-259, RNF-15, RNF-16. Archivos: `web/src/areas/administrado/pago/*.test.tsx`, `web/src/areas/institucion/pagos/*.test.tsx`.
- [ ] T267 [P] [PRUEBA] [US3] Prueba extremo a extremo de Playwright (flujo crítico «pagar») con el simulador y axe: pagar y aprobar, rechazar y reintentar sin crear otro expediente, repetir el webhook. Cubre: principio V, SC-203, SC-205. Archivos: `e2e/pagar-tramite.spec.ts`.

### Implementación del corte 3

- [ ] T268 [US3] Implementar en Domain `Pagos` (pago y estados, `FirmaDeWebhook`, traducción de estados del proveedor, `ReferenciaDeExpediente`). Cita de datos: `data-model.md` `pagos.*`, `eventos_pago.*`. Cubre: FR-216 a FR-222. Archivos: `src/MesaPartes.Domain/Pagos/`. Depende de T208, T258.
- [ ] T269 [US3] Implementar en Application el puerto `IPasarelaDePagos` y los casos de uso `IniciarPago`, `ProcesarNotificacionDePago` (transición condicionada con bloqueo de fila; efectos: expediente a `en_revision`, inicio del plazo con `CalculadoraDePlazos`, comprobante de pago, movimiento `pago_aprobado` y avisos), `ObtenerEstadoDelPago` y `Credenciales`. Cubre: FR-216 a FR-225, FR-254, FR-255. Archivos: `src/MesaPartes.Application/Pagos/`, `src/MesaPartes.Application/Puertos/IPasarelaDePagos.cs`. Depende de T209, T248, T268, T259, T261, T262.
- [ ] T270 [US3] Implementar en Infrastructure `ClienteMercadoPago` (`HttpClient` tipado con `Microsoft.Extensions.Http.Resilience`, tiempo de espera de 8 s, `X-Idempotency-Key`; API de **Orders** (R-222): `POST /v1/orders` con `type = online`, `processing_mode = manual`, `total_amount`, una partida, `external_reference`, `expiration_time` y `config.online` con las tres URL de retorno y `auto_return`, sin moneda ni URL de notificación en el cuerpo; `GET /v1/orders/{id}` con `transactions.payments[]`; verificación `GET /users/me` con `site_id` de Perú) con el token **de la institución en cada llamada**. Cubre: FR-216 a FR-219, FR-223, R-201. Archivos: `src/MesaPartes.Infrastructure/Pagos/ClienteMercadoPago.cs`. Depende de T269, T260.
- [ ] T271 [US3] Implementar en Infrastructure `PasarelaSimulada` y el firmador de webhooks (solo `Development` y `Testing`; el modo `Simulado` fuera de esos entornos impide arrancar) y registrar el adaptador según `MercadoPago:Modo`. Cubre: FR-224, FR-262, R-210. Archivos: `src/MesaPartes.Infrastructure/Pagos/PasarelaSimulada.cs`, `src/MesaPartes.Infrastructure/Pagos/FirmadorDeWebhooks.cs`, `src/MesaPartes.Infrastructure/InfraestructuraConfiguracion.cs`. Depende de T269, T264.
- [ ] T272 [US3] Implementar en Infrastructure la persistencia de `pagos`, `eventos_pago` (solo inserción, clave única `(institucion_id, orden_id, x_request_id)`) y `credenciales_pago` (cifrada con el sobre de la institución) con migración, RLS y índices únicos. Cita de datos: `data-model.md` `pagos.*`, `eventos_pago.*`, `credenciales_pago.*`. Cubre: FR-221, FR-223, RNF-18. Archivos: `src/MesaPartes.Infrastructure/Persistencia/Pagos/`, `src/MesaPartes.Infrastructure/Persistencia/Migraciones/`. Depende de T215, T268, T263.
- [ ] T273 [US3] Implementar en Api el `WebhookMercadoPagoController` (público, exento de CSRF y de sesión, con límite de cuerpo y de solicitudes, respuestas `200`, `401`, `503`), `PagosController` (`iniciarPago`, `obtenerEstadoDelPago`), `AdminPagosController` (credenciales) y el `DevMercadoPagoController` registrado solo en `Development` y `Testing`. Cubre: FR-216 a FR-220, FR-254, FR-262. Archivos: `src/MesaPartes.Api/Controladores/WebhookMercadoPagoController.cs`, `src/MesaPartes.Api/Controladores/PagosController.cs`, `src/MesaPartes.Api/Controladores/AdminPagosController.cs`, `src/MesaPartes.Api/Controladores/DevMercadoPagoController.cs`. Depende de T213, T269 a T272.
- [ ] T274 [US3] Implementar las pantallas 41 (con «Puede pagar con tarjeta o Yape»), 42 (redirección, confirmación y la ruta `/pago/retorno`), 43 (resultado) y la parte de credenciales de la 51 (con `CampoDeContrasena`). Cubre: FR-216, FR-220, FR-223, FR-224, FR-259, RNF-15. Archivos: `web/src/areas/administrado/pago/`, `web/src/areas/institucion/pagos/`. Depende de T266, T273.
- [ ] T275 [MANUAL] [US3] Preparar las credenciales de prueba de Mercado Pago en User Secrets. Instrucciones: (1) crear una aplicación de **Checkout Pro con la API de Orders** en el panel de Mercado Pago Developers de Perú (ya creada); (2) crear un usuario **vendedor** de prueba y un usuario **comprador** de prueba distintos (Orders no tiene credenciales de prueba: se usan las credenciales de las cuentas de prueba, R-222); (3) copiar el token de acceso y la **firma secreta** de Webhooks y guardarlos con `dotnet user-secrets set` (o desde la pantalla «Pagos en línea» en modo `prueba`); (4) registrar en el panel de Webhooks, con el tópico **«Order (Mercado Pago)»**, la dirección de notificación que muestra esa pantalla (no viaja en la orden); (5) no escribir nada en el repositorio. Cubre: FR-223, FR-224, principio III. Archivos: ninguno.
- [ ] T276 [MANUAL] [US3] Verificar en el sandbox de Mercado Pago Perú y registrar en `research.md` (R-202, R-221 y R-222): **la plantilla exacta del manifiesto de la firma y su función hash** (hoy es una suposición tomada de los pagos), unidad de `ts`, `data.id` alfanumérico en minúsculas, tolerancia, las acciones de orden que llegan (`order.processed` y las demás), que `checkout_url` llegue en la respuesta de la creación en modo de prueba, tarjetas de prueba de Perú (titular `APRO`, `OTHE`, `CONT` y `FUND`), y **si Yape aparece en la página de Checkout Pro Orders** con su tope (si no, se registra la limitación). Si algún hallazgo contradice el diseño, se detiene y se abre una enmienda (commit **P**) antes de seguir. Cubre: R-202, R-221. Archivos: `specs/002-tramites-pagos-derivacion/research.md`. Depende de T270, T275.
- [ ] T277 [MANUAL] [US3] Preparar el túnel de Cloudflare para la demostración en vivo. Instrucciones: (1) instalar `cloudflared` en la máquina de la demostración; (2) con la API local en marcha, ejecutar `cloudflared tunnel --url http://localhost:{puerto}` (la dirección `*.trycloudflare.com` cambia en cada ejecución; para una fija, usar un *named tunnel*); (3) configurar esa dirección como origen del Worker y comprobar `/api/institucion/actual`; (4) ensayar un pago de prueba. **Depende de que el Worker esté desplegado (T088 del módulo 1)**; mientras tanto la demostración usa el modo simulado. Cubre: FR-224, R-210. Archivos: ninguno.
- [ ] T278 [US3] [RECORRIDO] Recorrido en el navegador del corte 3 (`quickstart.md`, secciones 3 pasos 5 a 7, 4 y 5): pagar con el simulador (aprobado, rechazado, pendiente) y repetir el webhook; luego, con las credenciales de prueba, pagar con tarjeta y con Yape si el sandbox lo ofrece. Comprobar que el estado cambia solo por el webhook. Cubre: SC-202 a SC-205. Depende de T267, T273, T274.

**Punto de control del corte 3**: pruebas en verde, flujo crítico «pagar» en Playwright en verde, cobertura sin bajar del 90 %, recorrido hecho. T276 puede quedar abierta si el sandbox no está disponible, anotándolo.

---

## Corte 4: Bandejas, hoja de ruta, observación y subsanación (US4, US5, US9, US12; P1)

**Meta**: mesa de partes verifica con la lista de verificación y deriva (con desvío y motivo) u observa; el administrado subsana; el responsable de área toma, adjunta la respuesta y envía a aprobación; todo queda en una hoja de ruta de solo inserción, sin que nadie actúe sobre su propio expediente.

**Prueba independiente**: derivar un expediente de mesa de partes a Secretaría, observarlo, subsanarlo, llegar a «para aprobación», y comprobar la hoja de ruta, los conflictos de versión y el bloqueo del expediente propio.

### Pruebas del corte 4 (escribirlas primero; deben fallar)

- [ ] T279 [P] [PRUEBA] [US4] Pruebas unitarias de Domain: la tabla de transiciones **exhaustiva** (cada combinación permitida y cada prohibida por rol), la regla del propio expediente (solicitante y beneficiario por índice ciego del DNI), el motivo obligatorio del desvío, la lista de verificación (una fila por requisito que corresponda, más `relacion_estudiante` solo en representaciones; no se deriva con filas no conformes o sin marcar), observaciones múltiples con su plazo y suspensión. Cita de datos: `data-model.md` `movimientos.*`, `observaciones.*`, `verificaciones_requisito.*`. Cubre: FR-228 a FR-240, FR-263, FR-266, FR-270. Archivos: `tests/MesaPartes.Domain.Tests/Expedientes/`.
- [ ] T280 [P] [PRUEBA] [US4] Pruebas unitarias de Application `Gestion`: verificar y derivar, observar, tomar, devolver, adjuntar la respuesta, enviar a aprobación, archivar un observado con la subsanación vencida, bandejas por rol y área, y `versionEsperada`. Cubre: FR-229 a FR-239, FR-263, FR-266. Archivos: `tests/MesaPartes.Application.Tests/Gestion/`.
- [ ] T281 [P] [PRUEBA] [US4] Pruebas de integración de los endpoints de `Gestion` (`obtenerBandeja`, `obtenerExpedienteDeGestion`, `verificarYDerivar`, `observarExpediente`, `tomarExpediente`, `adjuntarRespuesta`, `enviarAAprobacion`, `devolverExpediente`, `archivarExpediente`): permisos por rol y área, `409 transicion_no_permitida`, `409 conflicto_de_estado` con dos solicitudes simultáneas, `403 expediente_propio` para solicitante y beneficiario con su auditoría, hoja de ruta de solo inserción (`UPDATE` y `DELETE` fallan), DNI oculto. Cubre: FR-230, FR-232, FR-234 a FR-240. Archivos: `tests/MesaPartes.Api.IntegrationTests/Gestion/`.
- [ ] T282 [P] [PRUEBA] [US9] Pruebas de integración de observación y subsanación: varias observaciones, plazo suspendido y reanudado, subsanación vencida, `subirAdjuntoDeSubsanacion` y `subsanarExpediente`, administrado ajeno `404`, seguimiento sin comentarios internos. Cubre: FR-215, FR-231, FR-233, FR-263. Archivos: `tests/MesaPartes.Api.IntegrationTests/Expedientes/SubsanacionTests.cs`.
- [ ] T283 [P] [PRUEBA] [US4] Pruebas de aislamiento de `verificaciones_requisito` y `observaciones`, y de que las bandejas no cruzan instituciones ni áreas. Cubre: RNF-18, SC-207. Archivos: `tests/MesaPartes.Api.IntegrationTests/Aislamiento/GestionAislamientoTests.cs`.
- [ ] T284 [P] [PRUEBA] [US4] Pruebas de interfaz de las pantallas 52 a 57, 46 y 45 (todas las situaciones del lienzo: bandejas con pestañas y «Archivar como no presentado», verificación con y sin representación, desvío con motivo, observación con requisitos preseleccionados, conflicto, expediente propio bloqueado). Cubre: FR-229 a FR-240, FR-266, RNF-16. Archivos: `web/src/areas/personal/**/*.test.tsx`, `web/src/areas/administrado/expedientes/*.test.tsx`.
- [ ] T285 [P] [PRUEBA] [US12] Prueba extremo a extremo de Playwright con axe: derivación completa a Secretaría, observación y subsanación, desvío con motivo y expediente propio bloqueado. Cubre: SC-205, principio V. Archivos: `e2e/hoja-de-ruta.spec.ts`.

### Implementación del corte 4

- [ ] T286 [US4] Implementar en Domain los estados y la tabla de transiciones, `Movimiento`, `Observacion`, `VerificacionDeRequisitos` y la regla del propio expediente. Cita de datos: `data-model.md` `movimientos.*`, `observaciones.*`, `verificaciones_requisito.*`. Cubre: FR-228 a FR-240, FR-263, FR-266. Archivos: `src/MesaPartes.Domain/Expedientes/`. Depende de T248, T279.
- [ ] T287 [US4] Implementar en Application `Gestion` (casos de uso, bandejas por rol y área, control optimista por versión, auditoría y avisos de observación a la casilla). Cubre: FR-229 a FR-239, FR-237, FR-266. Archivos: `src/MesaPartes.Application/Gestion/`. Depende de T209, T286, T280.
- [ ] T288 [US9] Implementar en Application la subsanación del administrado (adjuntos de subsanación, reanudación del plazo) y el seguimiento completo. Cubre: FR-215, FR-231, FR-233. Archivos: `src/MesaPartes.Application/Expedientes/`. Depende de T286, T282.
- [ ] T289 [US4] Implementar en Infrastructure las migraciones de `verificaciones_requisito` y `observaciones`, los índices de bandeja `(institucion_id, estado, area_actual_id, vence_en)` y `(institucion_id, estado, por_vencer_desde)` y las consultas paginadas. Cubre: FR-237, RNF-22, RNF-18. Archivos: `src/MesaPartes.Infrastructure/Persistencia/Expedientes/`. Depende de T215, T286, T283.
- [ ] T290 [US4] Implementar en Api el `GestionController` y los endpoints de subsanación, con el mapeo de `transicion_no_permitida`, `conflicto_de_estado` y `expediente_propio`. Cubre: FR-229 a FR-240. Archivos: `src/MesaPartes.Api/Controladores/GestionController.cs`. Depende de T213, T287 a T289, T281.
- [ ] T291 [US4] Implementar el área del personal del frontend: diseño con su menú, reemplazo de la bienvenida por las bandejas 52, 53 y 54 con pestañas y acciones. Cubre: FR-237, RNF-14, RNF-22. Archivos: `web/src/areas/personal/`. Depende de T284, T290.
- [ ] T292 [US4] Implementar las pantallas 55 (expediente y hoja de ruta con acciones según rol y estado), 57 (verificar y derivar) y 56 (observar). Cubre: FR-229 a FR-240, FR-266. Archivos: `web/src/areas/personal/expediente/`. Depende de T284, T290.
- [ ] T293 [US9] Implementar las pantallas 46 (subsanar) y completar la 45 (seguimiento con observaciones). Cubre: FR-215, FR-231. Archivos: `web/src/areas/administrado/expedientes/`. Depende de T284, T290.
- [ ] T294 [US4] [RECORRIDO] Recorrido en el navegador del corte 4 (`quickstart.md`, sección 3, pasos 8 a 11 y 16): verificar y derivar, derivar a otra área con motivo, observar y subsanar, tomar, adjuntar la respuesta y enviar a aprobación, intentar actuar sobre un expediente propio. Cubre: SC-205. Depende de T285, T291 a T293.

**Punto de control del corte 4**: pruebas en verde, derivación completa en Playwright, cobertura sin bajar del 90 %, recorrido hecho.

---

## Corte 5: Firma y notificación en la casilla (US6, US7; P1)

**Meta**: el director aprueba o deniega y firma con firma electrónica simple; Secretaría notifica la respuesta en la casilla con su constancia y los avisos por correo y SMS; el administrado la abre y queda el acuse automático.

**Prueba independiente**: resolver un expediente, notificarlo dentro y fuera del horario, abrirlo como administrado y comprobar la firma, el hash, la constancia, los avisos y la lectura.

### Pruebas del corte 5 (escribirlas primero; deben fallar)

- [ ] T295 [P] [PRUEBA] [US6] Pruebas unitarias de Domain `Firmas` (hash recalculado al firmar sobre el documento vigente, alteración detectada, denegar exige motivo, no se firma sin documento, devolver conserva la firma anterior) y `Notificaciones` (`surte_efecto_en` dentro y fuera del horario con el calendario, plazo de cinco días hábiles, primera lectura idempotente). Cita de datos: `data-model.md` `firmas.*`, `notificaciones_casilla.*`. Cubre: FR-246, FR-247, FR-248, FR-250, FR-251. Archivos: `tests/MesaPartes.Domain.Tests/Firmas/`, `tests/MesaPartes.Domain.Tests/Notificaciones/`.
- [ ] T296 [P] [PRUEBA] [US7] Pruebas unitarias de Application: resolver (director), notificar (depósito, constancia y mensajes en la misma transacción), abrir notificación, archivar notificado, devolver un resuelto para corregir. Cubre: FR-234, FR-246 a FR-252. Archivos: `tests/MesaPartes.Application.Tests/Notificaciones/`, `tests/MesaPartes.Application.Tests/Gestion/ResolverTests.cs`.
- [ ] T297 [P] [PRUEBA] [US6] Pruebas de integración de `resolverExpediente`, `notificarExpediente`, `listarNotificaciones` y `abrirNotificacion`: `403` si no es director o si es el solicitante o el beneficiario, `422` sin documento o sin motivo al denegar, documento reemplazado con hash recalculado, verificación de alteración, notificación dentro y fuera del horario, avisos publicados en la bandeja de salida **en la misma transacción**, el fallo de un aviso mantiene el depósito, lectura idempotente, otro administrado `404`, constancias de pago y notificación sin datos personales. Cubre: FR-244 a FR-252, SC-208. Archivos: `tests/MesaPartes.Api.IntegrationTests/Notificaciones/`, `tests/MesaPartes.Api.IntegrationTests/Firmas/`.
- [ ] T298 [P] [PRUEBA] [US7] Pruebas de aislamiento de `firmas`, `notificaciones_casilla` y `constancias`. Cubre: RNF-18, SC-207. Archivos: `tests/MesaPartes.Api.IntegrationTests/Aislamiento/NotificacionesAislamientoTests.cs`.
- [ ] T299 [P] [PRUEBA] [US7] Pruebas de interfaz de las pantallas 58, 59, 47 y 48 (los tres tipos de constancia y la lista de avisos y documentos): estados del lienzo, firma presentada como electrónica simple, «aviso no entregado», días hábiles restantes, acuse automático sin botón. Cubre: FR-246 a FR-251, RNF-16. Archivos: `web/src/areas/personal/expediente/*.test.tsx`, `web/src/areas/administrado/expedientes/*.test.tsx`.
- [ ] T300 [P] [PRUEBA] [US7] Prueba extremo a extremo de Playwright (flujo crítico «notificar en la casilla») con axe: resolver, notificar, abrir como administrado, ver la constancia. Cubre: principio V, SC-205, SC-208. Archivos: `e2e/notificar-casilla.spec.ts`.

### Implementación del corte 5

- [ ] T301 [US6] Implementar en Domain `Firmas` (con la verificación del hash) y `Notificaciones`. Cubre: FR-246, FR-248 a FR-251. Archivos: `src/MesaPartes.Domain/Firmas/`, `src/MesaPartes.Domain/Notificaciones/`. Depende de T209, T286, T295.
- [ ] T302 [US6] Implementar en Application resolver y firmar, notificar (constancia de notificación, mensajes de correo y SMS con plantillas en español sin datos personales innecesarios), abrir notificación, listar notificaciones, archivar notificado y devolver un resuelto. Cubre: FR-234, FR-246 a FR-252. Archivos: `src/MesaPartes.Application/Gestion/`, `src/MesaPartes.Application/Notificaciones/`, `src/MesaPartes.Application/Mensajeria/`. Depende de T249, T287, T301, T296.
- [ ] T303 [US6] Implementar en Infrastructure las migraciones de `firmas` (solo inserción) y `notificaciones_casilla`, y la integración con la bandeja de salida y la casilla. Cita de datos: `data-model.md` `firmas.*`, `notificaciones_casilla.*`. Cubre: FR-246, FR-249, RNF-18. Archivos: `src/MesaPartes.Infrastructure/Persistencia/Firmas/`, `src/MesaPartes.Infrastructure/Persistencia/Notificaciones/`. Depende de T215, T301, T298.
- [ ] T304 [US7] Implementar en Api los endpoints `resolverExpediente`, `notificarExpediente`, `listarNotificaciones`, `abrirNotificacion`, `listarConstancias` y `obtenerConstancia`. Cubre: FR-244 a FR-252. Archivos: `src/MesaPartes.Api/Controladores/`. Depende de T213, T302, T303, T297.
- [ ] T305 [US7] Implementar las pantallas 58 (aprobar y firmar), 59 (notificar), 47 (notificación recibida), 48 (los tres tipos de constancia) y las listas de avisos y documentos de la casilla. Cubre: FR-246 a FR-252, FR-244. Archivos: `web/src/areas/personal/expediente/`, `web/src/areas/administrado/expedientes/`. Depende de T299, T304.
- [ ] T306 [US7] [RECORRIDO] Recorrido en el navegador del corte 5 (`quickstart.md`, sección 3, pasos 12 a 15): firmar, notificar dentro y fuera del horario, abrir como administrado, ver y imprimir las constancias, comprobar los avisos en `/dev/mensajes`. Cubre: SC-205, SC-208. Depende de T300, T305.

**Punto de control del corte 5**: pruebas en verde; los **tres flujos críticos** (presentar, pagar y notificar) pasan en Playwright; cobertura sin bajar del 90 %; recorrido hecho. **Con este corte el módulo ya demuestra el ciclo completo.**

---

## Corte 6: Plazos, alertas y barrido (US8; P1)

**Meta**: los vencimientos se recalculan al cambiar el horario o los días inhábiles; el personal ve los expedientes por vencer y vencidos; el barrido avisa al tercer día hábil y archiva a los cinco días hábiles sin pago.

**Prueba independiente**: presentar un trámite con costo sin pagar y ver el aviso del tercer día y el archivo automático; cambiar el horario y ver el recálculo.

### Pruebas del corte 6 (escribirlas primero; deben fallar)

- [ ] T307 [P] [PRUEBA] [US8] Pruebas unitarias de Application: barrido (aviso del tercer día hábil, archivo automático a los 5 días hábiles, recordatorios de subsanación y de lectura), recálculo de vencimientos al cambiar horario o días inhábiles (conserva el valor anterior en un movimiento y no toca vencidos), marcado de pagos pendientes antiguos sin aprobarlos, limpieza de borradores y objetos huérfanos. Cubre: FR-241, FR-251, FR-256 a FR-258, R-209. Archivos: `tests/MesaPartes.Application.Tests/Plazos/`.
- [ ] T308 [P] [PRUEBA] [US8] Pruebas de integración de los trabajos con Testcontainers: cada barrido es idempotente, dos ejecuciones concurrentes no se pisan (`FOR UPDATE SKIP LOCKED`), el contexto de institución se fija antes de abrir la conexión, los argumentos solo llevan identificadores, y un pago aprobado después del archivo no reabre el expediente. Cubre: FR-258, R-209, RNF-26. Archivos: `tests/MesaPartes.Api.IntegrationTests/TareasEnSegundoPlano/`.
- [ ] T309 [P] [PRUEBA] [US8] Pruebas de integración de `obtenerAlertas` y de los indicadores de bandeja: por vencer y vencido derivados de `por_vencer_desde` y `vence_en`, umbral configurable, caché por institución invalidada al cambiar un estado, aislamiento. Cubre: FR-256, RNF-22. Archivos: `tests/MesaPartes.Api.IntegrationTests/Gestion/AlertasTests.cs`.
- [ ] T310 [P] [PRUEBA] [US8] Pruebas de interfaz: sellos «por vencer» y «vencido» en las bandejas, estado «archivado» y aviso del tercer día en las pantallas 43, 44 y 45. Cubre: FR-256, FR-258, RNF-16. Archivos: `web/src/areas/personal/bandejas/*.test.tsx`, `web/src/areas/administrado/expedientes/*.test.tsx`.
- [ ] T311 [P] [PRUEBA] [US8] Prueba de humo de rendimiento con k6 de las bandejas con 5 000 expedientes de una institución (p95 de la bandeja menor de 2 s), contra el Redis de Aspire y no el de Upstash. Cubre: RNF-22, SC-205. Archivos: `load/bandejas.js`, `load/sembrar-expedientes.ps1`.

### Implementación del corte 6

- [ ] T312 [US8] Implementar en Application `Plazos` (recálculo de vencimientos, barrido de expedientes, alertas) reutilizando `CalculadoraDePlazos`. Cubre: FR-241 a FR-243, FR-256 a FR-258. Archivos: `src/MesaPartes.Application/Plazos/`. Depende de T209, T287, T307.
- [ ] T313 [US8] Implementar en Infrastructure los trabajos de Hangfire `BarridoDeExpedientes` (cada 10 minutos por institución), `RecalcularVencimientos`, `RevisarPagosPendientes` (cada 30 minutos, solo marca) y `LimpiarBorradores` (diario), con argumentos solo de identificadores. Cubre: FR-258, R-209. Archivos: `src/MesaPartes.Infrastructure/TareasEnSegundoPlano/`. Depende de T312, T308.
- [ ] T314 [US8] **Enmienda cruzada**: declarar en Application del módulo 1 el puerto `INotificadorDeCambioDeCalendario` (implementación por defecto sin efecto) y llamarlo desde los casos de uso de horario y de días inhábiles; el módulo 2 lo implementa publicando `RecalcularVencimientos(institucion_id)`. Cubre: FR-257, R-208. Archivos: `src/MesaPartes.Application/Administracion/`, `src/MesaPartes.Infrastructure/TareasEnSegundoPlano/`. Depende de T312, T204.
- [ ] T315 [US8] Implementar en Api `obtenerAlertas` con HybridCache `alertas:{institucion_id}` (60 s, sin datos personales) e invalidación por cambio de estado, y los indicadores `porVencer` y `vencido` en la bandeja. Cubre: FR-256, RNF-22. Archivos: `src/MesaPartes.Api/Controladores/GestionController.cs`, `src/MesaPartes.Application/Plazos/Alertas.cs`. Depende de T312, T309.
- [ ] T316 [US8] Implementar en el frontend las tarjetas y sellos de «por vencer» y «vencido», el estado «archivado» y el aviso del tercer día en la casilla. Cubre: FR-256, FR-258. Archivos: `web/src/areas/personal/bandejas/`, `web/src/areas/administrado/expedientes/`. Depende de T310, T315.
- [ ] T317 [MANUAL] [US8] Decisión de despliegue: para producción, fijar **réplicas mínimas 1** en Azure Container Apps de modo que el barrido corra a su hora (con réplicas en cero solo corre al volver el tráfico); anotarlo en las tareas T137 y T138 del módulo 1 o en una enmienda y en `docs/arquitectura/03-despliegue.md`. Cubre: R-209, R-23 del módulo 1. Archivos: `docs/arquitectura/03-despliegue.md`.
- [ ] T318 [US8] [RECORRIDO] Recorrido en el navegador del corte 6: presentar un trámite con costo sin pagar, adelantar el reloj de pruebas y ver el aviso del tercer día y el archivo; cambiar el horario y ver el recálculo en la hoja de ruta; ver los sellos de vencimiento y ejecutar la prueba de k6. Cubre: SC-206, RNF-22. Depende de T311, T313 a T316.

**Punto de control del corte 6**: pruebas en verde, k6 dentro del objetivo, cobertura sin bajar del 90 %, recorrido hecho.

---

## Corte 7: Pagos por reembolsar y reembolso manual (US13; P1)

**Meta**: un pago que llega con el expediente archivado avisa al administrado y al administrador, aparece en «Pagos por reembolsar» y el administrador solicita el reembolso **solo a través de Mercado Pago**, con motivo y confirmación; el pago pasa a «reembolsado» cuando el proveedor lo confirma.

**Prueba independiente**: con el simulador, pagar un expediente archivado, ver los avisos y la lista, solicitar el reembolso, recibir la confirmación y ver que sale de la lista; repetir el reembolso y comprobar que no se duplica.

### Pruebas del corte 7 (escribirlas primero; deben fallar)

- [ ] T319 [P] [PRUEBA] [US13] Pruebas unitarias de Domain: `Reembolso` (estados, solo uno activo por pago, motivo obligatorio), regla de la vista `pagos_por_reembolsar` (aprobado con expediente archivado o con segundo pago, sin reembolso activo) y que no existe ninguna operación para marcar una devolución hecha por otro medio. Cita de datos: `data-model.md` `reembolsos.*`. Cubre: FR-227, FR-265, FR-267. Archivos: `tests/MesaPartes.Domain.Tests/Pagos/ReembolsoTests.cs`.
- [ ] T320 [P] [PRUEBA] [US13] Pruebas unitarias de Application: pago tardío (aviso al administrado por casilla, correo y SMS y al administrador, **una sola vez** aunque el webhook se repita), solicitar reembolso (confirmación, `X-Idempotency-Key`, `409` si ya se solicitó, `502` que conserva el motivo), confirmación por webhook que pasa el pago a `reembolsado` y avisa al administrado. Cubre: FR-227, FR-265, FR-267. Archivos: `tests/MesaPartes.Application.Tests/Pagos/ReembolsosTests.cs`.
- [ ] T321 [P] [PRUEBA] [US13] Pruebas de integración de `listarPagosPorReembolsar` y `solicitarReembolso`: solo el administrador de la institución, sin datos de tarjeta ni de otras instituciones, auditoría con quién, cuándo y motivo, pago de Yape o de tarjeta igual, aislamiento de `reembolsos`. Cubre: FR-267, RNF-18, SC-207. Archivos: `tests/MesaPartes.Api.IntegrationTests/Pagos/ReembolsosTests.cs`.
- [ ] T322 [P] [PRUEBA] [US13] Pruebas de interfaz de la pantalla 51 (sección «Pagos por reembolsar»: lista, confirmación con motivo, sin motivo, procesando, error, éxito y vacío) y del estado «pago recibido con expediente archivado» en las pantallas 43 y 45. Cubre: FR-265, FR-267, RNF-16. Archivos: `web/src/areas/institucion/pagos/*.test.tsx`, `web/src/areas/administrado/pago/*.test.tsx`.
- [ ] T323 [P] [PRUEBA] [US13] Prueba extremo a extremo de Playwright: pago tardío, lista, reembolso y confirmación con el simulador. Cubre: SC-205, principio V. Archivos: `e2e/reembolso-manual.spec.ts`.

### Implementación del corte 7

- [ ] T324 [US13] Implementar en Domain `Reembolso` y la regla de la vista. Cubre: FR-227, FR-267. Archivos: `src/MesaPartes.Domain/Pagos/Reembolso.cs`. Depende de T268, T319.
- [ ] T325 [US13] Implementar en Application los avisos del pago tardío, `SolicitarReembolso`, el procesamiento de la confirmación del reembolso y ampliar `ClienteMercadoPago` con `POST /v1/orders/{id}/refund` (reembolso total, cuerpo vacío, con `X-Idempotency-Key`, respuesta `201`, plazo de 180 días; R-222). Cubre: FR-227, FR-265, FR-267. Archivos: `src/MesaPartes.Application/Pagos/`, `src/MesaPartes.Infrastructure/Pagos/ClienteMercadoPago.cs`. Depende de T269, T270, T324, T320.
- [ ] T326 [US13] Implementar en Infrastructure la migración de `reembolsos` y de la vista `pagos_por_reembolsar` con RLS, y el reembolso en `PasarelaSimulada` (resultado `reembolsado` en el simulador). Cita de datos: `data-model.md` `reembolsos.*`. Cubre: FR-267, RNF-18. Archivos: `src/MesaPartes.Infrastructure/Persistencia/Pagos/`, `src/MesaPartes.Infrastructure/Pagos/PasarelaSimulada.cs`. Depende de T215, T271, T324, T321.
- [ ] T327 [US13] Implementar en Api `listarPagosPorReembolsar` y `solicitarReembolso` con sus errores. Cubre: FR-267. Archivos: `src/MesaPartes.Api/Controladores/AdminPagosController.cs`. Depende de T213, T325, T326, T321.
- [ ] T328 [US13] Implementar en el frontend la sección «Pagos por reembolsar» de la pantalla 51 y los estados de pago recibido con expediente archivado en las pantallas 43 y 45. Cubre: FR-265, FR-267. Archivos: `web/src/areas/institucion/pagos/`, `web/src/areas/administrado/pago/`. Depende de T322, T327.
- [ ] T329 [MANUAL] [US13] Verificar en el sandbox de Mercado Pago si el reembolso funciona con un pago con tarjeta y con un pago con Yape, y anotar el resultado en `research.md` R-221. Si el proveedor rechaza el reembolso de algún medio, comprobar que la pantalla muestra el mensaje y el pago sigue en la lista. Cubre: R-221, FR-267. Archivos: `specs/002-tramites-pagos-derivacion/research.md`. Depende de T275, T325.
- [ ] T330 [US13] [RECORRIDO] Recorrido en el navegador del corte 7 (`quickstart.md`, sección 4): pagar un expediente archivado, ver los avisos y la lista, solicitar el reembolso y recibir la confirmación. Cubre: SC-205. Depende de T323, T327, T328.

**Punto de control del corte 7**: pruebas en verde, cobertura sin bajar del 90 %, recorrido hecho.

---

## Corte 8 [OPCIONAL]: Verificación pública de constancias (US10; P2)

**Meta**: cualquier persona comprueba una constancia por su código, sin datos personales. Se hace solo si, terminados los cortes 1 a 7, sobra tiempo antes del 9 de diciembre.

- [ ] T331 [P] [PRUEBA] [OPCIONAL] [US10] Pruebas de integración de `verificarConstancia`: código válido (tipo, número, fecha y hora e institución, sin datos personales), inexistente con respuesta idéntica, límite de solicitudes, institución desactivada, código no deducible a partir de otro, código en el cuerpo y nunca en la ruta. Cubre: FR-245, SC-209. Archivos: `tests/MesaPartes.Api.IntegrationTests/Constancias/VerificacionPublicaTests.cs`.
- [ ] T332 [MANUAL] [OPCIONAL] [US10] Diseñar la pantalla pública de verificación en el lienzo (versión nueva) y aprobarla antes de implementarla, con su nota en el README (commits **P**). Cubre: FR-245. Archivos: `docs/prototipos/README.md`.
- [ ] T333 [OPCIONAL] [US10] Implementar en Application y Api `verificarConstancia` con límite de solicitudes y respuesta idéntica para códigos inexistentes. Cubre: FR-245. Archivos: `src/MesaPartes.Application/Constancias/`, `src/MesaPartes.Api/Controladores/ConstanciasController.cs`. Depende de T304, T331.
- [ ] T334 [OPCIONAL] [US10] Implementar la página pública de verificación del frontend según el diseño aprobado, con sus pruebas de interfaz. Cubre: FR-245. Archivos: `web/src/areas/comun/verificar/`. Depende de T332, T333.
- [ ] T335 [OPCIONAL] [US10] [RECORRIDO] Recorrido en el navegador: verificar una constancia de cada tipo y un código inexistente. Cubre: SC-209. Depende de T334.

---

## Fase final: Cierre y verificación

- [ ] T336 Verificar la cobertura de líneas de las **dos puertas** (Domain y Application; Infrastructure y Api) con Coverlet y corregir hasta superar el 90 % en cada una, sin código generado ni migraciones. Cubre: RNF-21, SC-210, principio V. Archivos: configuración de cobertura de la integración continua. Depende de los cortes 1 a 7.
- [ ] T337 Ejecutar axe con Playwright sobre las pantallas 37 a 60 y corregir los incumplimientos de WCAG 2.1 AA. Cubre: RNF-23, principio VII. Archivos: `e2e/accesibilidad-modulo-2.spec.ts`. Depende de los cortes 1 a 7.
- [ ] T338 Revisar registros, trazas y respuestas de todos los escenarios del módulo en busca de DNI, nombres, correos, celulares, tokens, secretos y datos de tarjeta de prueba, y revisar que no hay secretos en el código ni en el repositorio. Cubre: SC-007, SC-204, RNF-19, RNF-20, principio III. Archivos: `tests/MesaPartes.Api.IntegrationTests/Registros/RegistrosDelModuloDosTests.cs`. Depende de los cortes 1 a 7.
- [ ] T339 [MANUAL] Verificar en El Peruano y anotar: el número del artículo del TUO de la Ley 27444 sobre observaciones y subsanación (PA-01) y el literal exacto del Decreto Legislativo 1246 sobre la copia del DNI. Si se confirman, abrir una enmienda (commit **P**) para decidir si la interfaz los cita; hasta entonces la interfaz **no cita números**. Cubre: PA-01, FR-271, principio I. Archivos: `specs/002-tramites-pagos-derivacion/spec.md`.
- [ ] T340 [MANUAL] Validar con asesoría legal la convención de cómputo de plazos (día cero no contado, vencimiento al cierre del último tramo) y los plazos de conservación provisionales (research R-208 y R-219), y anotar el resultado. Cubre: principio I, Ley 29733. Archivos: `specs/002-tramites-pagos-derivacion/research.md`.
- [ ] T341 Actualizar `docs/arquitectura/` marcando como implementado lo que ya lo esté, completar `docs/trazabilidad.md` con las tareas y commits finales y anotar la última versión del lienzo. Cubre: principio VIII. Archivos: `docs/arquitectura/*.md`, `docs/trazabilidad.md`, `docs/prototipos/README.md`. Depende de T336 a T338.
- [ ] T342 Ejecutar la guía `quickstart.md` completa en un entorno limpio y registrar el resultado (modo simulado y, si hay credenciales, modo de prueba). Cubre: SC-201 a SC-210. Archivos: ninguno. Depende de T336 a T338.
- [ ] T343 [MANUAL] Hacer la prueba de usabilidad con al menos 5 personas: presentar un trámite con costo y entender el estado del expediente sin ayuda; con guion y registro de resultados. Cubre: SC-211, SC-201. Archivos: `docs/usabilidad/modulo-2.md`. Depende de T342.
- [ ] T344 [RECORRIDO] Recorrido final en el navegador, de punta a punta, con las tres personas (administrado, personal y administrador) y, si el Worker está desplegado, la demostración con el túnel de Cloudflare (T277). Cubre: SC-205, SC-210. Depende de T342.
- [ ] T345 Cerrar el módulo: revisar la verificación contra la constitución del plan, marcar la lista de calidad de la especificación, confirmar las pruebas en verde y **publicar solo con `tools/dev/Publicar.ps1`** (nunca con `git push` directo). Cubre: principios V y IX. Archivos: `specs/002-tramites-pagos-derivacion/checklists/requirements.md`. Depende de T336 a T344.

---

## Tareas agregadas durante la implementación

- [x] T346 [PRUEBA] (P114) Hacer que las pruebas de integración no dependan de la fecha real en que se ejecutan. Desde el 1 de diciembre de 2026 a las 12:00 (UTC), `RlsCompletoTests`, `UnicidadYCasillaTests` y las demás pruebas que registran un administrado fallan: la migración siembra los textos legales con `now()` y la API, con el reloj simulado fijo en esa hora, ya no los encuentra vigentes. Se alinea esa vigencia al inicio del reloj simulado al preparar cada base de prueba, y se revisa el resto de la suite (backend y web) en busca de fechas fijas comparadas con el reloj real. Cubre: principio V. Archivos: `tests/MesaPartes.Api.IntegrationTests/Aislamiento/EsquemaInicial.cs`, `tests/MesaPartes.Api.IntegrationTests/Soporte/RelojSimulado.cs`.
  - **Notas de implementación**: era la única dependencia de la fecha real. `EsquemaInicial.PrepararAsync` (el único punto que migra las bases de prueba) fija la vigencia de los textos sembrados un día antes de `RelojSimulado.InicioPorDefecto`, y ninguna prueba arranca su reloj antes de ese día. Revisado el resto: las fechas fijas de las pruebas de días inhábiles, plazos, auditoría y mensajería se comparan solo con el reloj simulado; el bloqueo de 15 minutos usa el reloj real de Identity en la API y en la consulta, y las pruebas web usan relojes falsos o fechas de 2099. En verde: 17 de las dos clases citadas, 101 de registro, autenticación y horario, y 222 de las clases que preparan el esquema.

---

## Dependencias entre cortes y entre tareas

```text
Preparación (T201 a T205) ──▶ Fundamentos (T206 a T216) ──▶ Corte 1 (US1)
Corte 1 ──▶ Corte 2 (presentación) ──▶ Corte 3 (pago)  ──┐
                     │                                    ├──▶ Corte 4 (hoja de ruta; los gratuitos no necesitan el corte 3)
                     └────────────────────────────────────┘
Corte 4 ──▶ Corte 5 (firma y notificación) ──▶ Corte 6 (plazos y barrido: usa los cortes 3 y 4)
Corte 3 y Corte 6 ──▶ Corte 7 (pago tardío necesita el archivo automático del corte 6)
Corte 5 ──▶ Corte 8 (opcional)
Cortes 1 a 7 ──▶ Cierre (T336 a T345)
```

- **Dentro de cada corte**: las [PRUEBA] van primero y en paralelo entre sí; luego Domain, luego Application, luego Infrastructure y Api (en ese orden por las dependencias de capas), luego el frontend, y al final el [RECORRIDO].
- **Entre módulos**: las enmiendas cruzadas al módulo 1 son T226 (puerto de trámites activos), T254 (contadores de la casilla), T235 (tipo de institución) y T314 (aviso de cambio de calendario). Cada cambio de **contrato** del módulo 1 se confirma como commit **P** aparte, no como tarea T.
- **[MANUAL] en paralelo**: T253 (bucket de R2), T275 a T277 (Mercado Pago y túnel), T317, T329, T339, T340 y T343 se pueden hacer mientras se escribe código; el código y las pruebas usan los adaptadores simulados y el almacén en memoria.

## Oportunidades de paralelismo

- Todas las [PRUEBA] de un corte entre sí (distintos archivos); T202 a T205 entre sí; T206, T207, T210, T212, T214 y T216 entre sí.
- Domain `Documentos` (T247) y `Pagos` (T268) con otras piezas de Domain de otros cortes si hay más de una persona.
- El frontend de un corte en paralelo con Infrastructure y Api cuando el cliente ya está generado desde el contrato (T202, T231).
- Los cortes 6 y 7 pueden empezar sus pruebas mientras termina el corte 5.

## Orden de recorte (solo si hay retraso)

Con la entrega del 11 y el objetivo del 9, **todas las historias P1 entran**; si aun así hay retraso, se recorta de arriba hacia abajo, confirmando cada decisión:

1. **Corte 8 completo** (T331 a T335), que ya es opcional.
2. **Recordatorios del barrido** (parte de T307, T312 y T313): se conservan el aviso del tercer día y el archivo automático, que son requisitos (FR-258).
3. **Alertas con caché** (T309 y T315): quedan los indicadores calculados al leer, sin el conteo cacheado.
4. **Reembolso manual** (T321, T325 a T328, T329 y T330 del corte 7): se conserva el aviso del pago tardío (FR-265) y la lista de «Pagos por reembolsar»; el reembolso solo por Mercado Pago pasaría a una enmienda.
5. **Prueba de usabilidad** (T343), que depende de tener a las personas disponibles.

**NUNCA se recortan**: los cortes 1 a 5 (contienen los flujos críticos de la constitución: presentar, pagar y notificar), las pruebas antes de la implementación, el aislamiento por institución, el cifrado de adjuntos y credenciales, la validación del webhook y la idempotencia del pago, la cobertura del 90 % en las dos puertas y la verificación de que el simulador no llega a producción.

## Estrategia de implementación

1. Completar la preparación y los fundamentos; la calculadora de plazos y los ayudantes de persistencia se usan en todos los cortes.
2. Entregar los cortes **1, 2 y 3** (catálogo, presentación y pago): ya permiten presentar y pagar. **Detenerse y validar** con el recorrido de cada corte.
3. Entregar los cortes **4 y 5**: hoja de ruta, firma y notificación; con ellos pasan los tres flujos críticos.
4. Entregar los cortes **6 y 7**: plazos, barrido y reembolsos.
5. Cierre: cobertura, accesibilidad, revisión de registros, verificación manual de las normas pendientes, quickstart completo y publicación.

### Notas

- Cada commit incluye su identificador (T### para la implementación, P### para el proceso) y un mensaje en español; el flujo de integración continua lo valida.
- Ninguna tarea instala paquetes o herramientas por su cuenta (no hay paquetes nuevos); toda acción externa está en una tarea [MANUAL].
- Las credenciales y secretos de Mercado Pago, de R2 y de Key Vault no se escriben en el repositorio (principio III).
- Si una tarea descubre una decisión no especificada, se detiene y se abre una enmienda (commit **P**) antes de continuar (principio IX).
- Las verificaciones pendientes de El Peruano (PA-01 y el literal del Decreto Legislativo 1246) no bloquean ningún corte; la interfaz no cita números.
