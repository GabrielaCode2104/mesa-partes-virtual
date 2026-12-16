# Resultados de las pruebas de carga con k6

Aquí se guardan, con la marca de tiempo en el nombre, los resultados de `tools/carga/humo.js`, `tools/carga/local-estres.js` y `tools/carga/demo-render.js`. Cada corrida deja un `.json` y un `.html` sencillo que se abre sin conexión. Los comandos, los umbrales y la forma de leer los resultados están en `docs/pruebas-de-carga.md`.

Corridas del 15 de diciembre de 2026 (T519), con k6 v2.4.0 en una laptop de 7,8 GB:

| Archivo | Prueba | Resultado |
|---------|--------|-----------|
| `humo-2026-12-16T00-53-39-618Z` | humo local | cumple; p95 41 ms, p99 53 ms, 0 % de errores |
| `estres-local-2026-12-16T00-58-05-595Z` | estrés local, 60 usuarios virtuales | cumple; lectura p95 391 ms y p99 986 ms, escritura p95 753 ms y p99 1 593 ms, 0 % de errores; sin quiebre sostenido |
| `demo-render-2026-12-16T01-01-38-161Z` | demostración en Render, primera corrida | NO cumple p99: p95 408 ms, p99 2 244 ms |
| `demo-render-2026-12-16T01-02-57-080Z` | demostración en Render, repetición | cumple; p95 295 ms, p99 412 ms |
