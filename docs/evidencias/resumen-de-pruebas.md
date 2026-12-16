# Resumen de pruebas

Reúne los resultados de las pruebas de extremo a extremo, de carga y de cobertura. Las cifras salen solo de `docs/evidencias/k6/`, `docs/evidencias/e2e/criterio.json`, el CI #122, las notas de `specs/002-tramites-pagos-derivacion/tasks.md` y el código. Cuando una cifra no consta en esos archivos se escribe «pendiente de captura» y no se estima.

## Resumen para la entrega

| Área | Resultado | Estado |
|------|-----------|--------|
| Extremo a extremo (sección 1) | 13 de 13 escenarios y 5 de 5 críticos | Con dato real |
| Carga con k6 (sección 2) | Estrés local cumple todos los umbrales; Render cumple en la repetición | Con dato real |
| Frontend (sección 3) | 1 588 pruebas en 94 archivos en verde | Con dato real, CI #122 |
| Backend (sección 3) | 4 135 pruebas: 4 119 pasan, 0 fallan, 16 omitidas a propósito | Con dato real, CI #122 |
| Worker (sección 3) | 20 pruebas en 1 archivo | Con dato real, CI #122 |
| Cobertura de líneas (sección 3) | 97,29 % y 94,84 %, ambas sobre el umbral del 90 % | Con dato real, CI #122 |

## 1. Extremo a extremo (criterio 6)

Herramienta. Playwright con axe (reglas WCAG 2 A y AA, 2.1 A y AA) sobre Chromium, contra el stack local de Aspire. Comando `npm run e2e` y luego `npm run e2e:criterio`. Detalle y criterio en `docs/pruebas-e2e.md`. Evidencia en `docs/evidencias/e2e/criterio.json`, generada el 16 de diciembre de 2026 (UTC).

| Resultado | Valor |
|-----------|-------|
| Escenarios automatizados aprobados | **13 de 13** (100 %, mínimo exigido 90 %) |
| Escenarios críticos aprobados | **5 de 5** (E2E-01 a E2E-05) |
| Criterio | **Se cumple** |
| Escenarios manuales | 3 (E2E-14, E2E-15 y E2E-16), por usar códigos de un solo uso o el entorno del proveedor de pagos |

Historia de las corridas (notas de `tasks.md`). Las primeras rondas dieron 6 de 13 y luego 9 de 13. La ronda 1 de la enmienda 38 dio 11 de 13. La primera ronda de la enmienda 39 dio 12 de 13 y la segunda **13 de 13**. Las causas que no eran de la aplicación fueron de la prueba o del entorno (resolución de nombres de Node en Windows, códigos TOTP repetidos en la misma ventana de 30 segundos, bandeja paginada, la pestaña «Avisos» de la casilla y la ruta del trámite sembrado). Dos fueron defectos reales de la aplicación y se corrigieron con su prueba en rojo primero. Son el nombre accesible de los enlaces de la bandeja (T524, FR-338) y la marca «Reemplazado» en el legajo (T526, FR-339). No se cambió ningún escenario para que pasara, salvo E2E-05, que se reescribió para seguir el flujo real de la ruta sin cambiar su objetivo ni sus aserciones críticas.

## 2. Carga con k6 (criterio 13)

Herramienta. k6 v2.4.0. Scripts en `tools/carga/`, comandos y umbrales en `docs/pruebas-de-carga.md`. Corridas del 15 de diciembre de 2026 en una laptop de 7,8 GB de RAM que ejecutaba a la vez k6, Aspire (PostgreSQL, API, Worker) y Vite.

Umbrales. Lectura pública, p95 menor que 800 ms, p99 menor que 1 500 ms y errores menores que 1 %. Escritura (presentar un trámite con PDF), p95 menor que 2 500 ms, p99 menor que 5 000 ms y errores menores que 2 %.

| Prueba | Archivo | Resultado | Lectura p95 | Lectura p99 | Escritura p95 | Escritura p99 | Errores |
|--------|---------|-----------|-------------|-------------|---------------|---------------|---------|
| Humo local, 1 usuario, 20 s | `humo-2026-12-16T00-53-39-618Z` | Cumple | 41 ms | 53 ms | no aplica | no aplica | 0 % |
| Estrés local, hasta 60 usuarios, unos 4 min 12 s | `estres-local-2026-12-16T00-58-05-595Z` | Cumple todos los umbrales | 391 ms | 986 ms | 753 ms | 1 593 ms | 0 % |
| Demostración en Render, solo lectura, primera corrida | `demo-render-2026-12-16T01-01-38-161Z` | **No cumple p99** | 408 ms | 2 244 ms | no aplica | no aplica | 0 % |
| Demostración en Render, repetición | `demo-render-2026-12-16T01-02-57-080Z` | Cumple | 295 ms | 412 ms | no aplica | no aplica | 0 % |

Volumen del estrés local. 22 793 solicitudes HTTP y 7 597 iteraciones, con 0 % de errores. Volumen de la demostración en Render. 349 solicitudes en la primera corrida y 393 en la repetición, con 5 usuarios virtuales, 0 % de errores y ningún bloqueo de borde de Cloudflare. Las dos corridas de Render se conservan como evidencia, porque la primera quedó fuera del umbral de p99 por picos de latencia (máximo de 2 959 ms) y la repetición lo cumplió.

### Estrés local por etapa

Seis etapas de unos 40 segundos con 6, 12, 21, 33, 45 y 60 usuarios de lectura, y de 2 a 15 de escritura (un cuarto de los usuarios).

| Etapa de lectura | Usuarios | p95 | p99 | Cumple |
|------------------|----------|-----|-----|--------|
| lectura-1 | 6 | 29 ms | 42 ms | sí |
| lectura-2 | 12 | 181 ms | 1 867 ms | no |
| lectura-3 | 21 | 236 ms | 686 ms | sí |
| lectura-4 | 33 | 987 ms | 5 919 ms | no |
| lectura-5 | 45 | 390 ms | 538 ms | sí |
| lectura-6 | 60 | 390 ms | 496 ms | sí |

| Etapa de escritura | Usuarios | p95 | p99 | Cumple |
|--------------------|----------|-----|-----|--------|
| escritura-1 | 2 | 80 ms | 286 ms | sí |
| escritura-2 | 3 | 959 ms | 2 099 ms | sí |
| escritura-3 | 5 | 411 ms | 1 700 ms | sí |
| escritura-4 | 8 | 1 450 ms | 6 503 ms | no |
| escritura-5 | 11 | 716 ms | 900 ms | sí |
| escritura-6 | 15 | 631 ms | 813 ms | sí |

Punto de quiebre. **Ninguno sostenido.** Las etapas de 12 y 33 usuarios en lectura y la de 8 en escritura perdieron su límite de p99, pero las etapas siguientes, con más usuarios, volvieron a cumplir. Las notas de la enmienda 37 lo atribuyen a picos de CPU de la misma laptop, no a la aplicación. Esa atribución es una interpretación y no se aisló con una medición aparte, así que no debe leerse como una capacidad garantizada. La memoria libre mínima del equipo fue de 488 MB, sin faltante de memoria.

Límites de las mediciones.

- La escritura usa una sola sesión compartida por todos los usuarios virtuales.
- La demostración en Render es de solo lectura y usa 5 usuarios virtuales. La escritura no se midió contra Render.
- Las mediciones locales están limitadas por un equipo de 7,8 GB de RAM que ejecutaba a la vez el generador de carga y el sistema.
- No hay una medición de producción con varias instancias.

## 3. Pruebas unitarias, de integración y cobertura

| Dato | Valor |
|------|-------|
| Suite del frontend (Vitest), CI #122 | 1 588 pruebas en 94 archivos, en verde (typecheck limpio al cerrar T526) |
| Suite del backend, CI #122, total de pruebas | **4 135**: 4 119 pasan, 0 fallan y 16 omitidas |
| Backend por proyecto | Integración de la API 1 231, Application 1 271, Architecture 66 y Domain 1 567 |
| Pruebas omitidas del backend | 16, las de Neon, Upstash y R2, que requieren servicios reales y el CI omite a propósito |
| Suite del Worker, CI #122 | 20 pruebas en 1 archivo |
| Linter de OpenAPI | No tiene total de pruebas. Es una validación bloqueante del contrato |
| Pruebas del generador de resúmenes de k6 | 23 en verde (nota de `docs/pruebas-de-carga.md`) |
| Umbral de cobertura de líneas exigido por el CI | 90 % en `Domain` con `Application` y 90 % en `Infrastructure` con `Api`, bloqueante (`.github/workflows/ci.yml`) |
| Cobertura de líneas medida, `Domain` con `Application` (CI #122) | **97,29 %** (4 669 de 4 799), sobre el umbral bloqueante del 90 % |
| Cobertura de líneas medida, `Infrastructure` con `Api` (CI #122) | **94,84 %** (11 556 de 12 185), sobre el umbral bloqueante del 90 % |
| Cobertura de ramas (CI #122) | Solo reporte, sin umbral: 89,19 % en `Domain` con `Application` y 79,33 % en `Infrastructure` con `Api` |

La cobertura se mide con coverlet y se resume con ReportGenerator, excluyendo código generado, migraciones y `Program.cs`. El informe HTML de cada corrida del CI se sube como artefacto llamado `informe-de-cobertura`. Las cifras de esta sección son las del CI #122. Un cambio de lógica de negocio siempre entra con su prueba unitaria escrita antes, y las notas de cada tarea de `tasks.md` dicen cuáles pruebas se vieron en rojo.

Las pruebas de integración usan PostgreSQL en contenedor con Testcontainers. Las de categoría `Cloud` usan Neon y R2 reales y no se incluyen en esta evidencia.

## 4. Datos pendientes de captura

Ninguno. Las cifras del backend, el Worker y la cobertura se tomaron del CI #122 (enmienda 42). El linter de OpenAPI no cuenta pruebas, porque es una validación bloqueante del contrato.
