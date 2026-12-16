# Pruebas de extremo a extremo con Playwright

Evidencia del criterio 6 de la rúbrica. Las decisiones están en `specs/002-tramites-pagos-derivacion/research.md` (R-236), el criterio en `spec.md` (FR-330, FR-331 y SC-212) y la tarea es T300.

## Criterio de aprobación

La corrida se aprueba cuando se cumplen las dos condiciones.

1. Pasa al menos el 90 % de los escenarios automatizados. Son 13, así que deben pasar al menos 12.
2. Pasan los cinco escenarios críticos, E2E-01 a E2E-05.

Un escenario omitido por falta de variables **no cuenta como aprobado**. Con 13 escenarios, solo se tolera que falle o se omita uno que no sea crítico.

## Escenarios

| Id | Carácter | Escenario | Cuentas | Archivo |
|----|----------|-----------|---------|---------|
| E2E-01 | crítico | Consulta pública del TUPA sin sesión, con catálogo y detalle | ninguna | `acceso.spec.ts` |
| E2E-02 | crítico | Inicio de sesión del personal con segundo factor y bandeja | MESA | `acceso.spec.ts` |
| E2E-03 | crítico | Presentar un trámite como ciudadano con PDF, por las pantallas | ADMINISTRADO | `presentar-tramite.spec.ts` |
| E2E-04 | crítico | Derivación a Secretaría, que el responsable toma | ADMINISTRADO, MESA, RESPONSABLE | `hoja-de-ruta.spec.ts` |
| E2E-05 | crítico | Flujo real de la ruta: mesa verifica y deriva, Secretaría toma y da el visto bueno, Dirección toma, adjunta el documento resultado y firma, mesa notifica y el administrado abre la notificación en su casilla | ADMINISTRADO, MESA, RESPONSABLE, DIRECCION | `notificar-casilla.spec.ts` |
| E2E-06 | normal | Observación y subsanación | ADMINISTRADO, MESA | `hoja-de-ruta.spec.ts` |
| E2E-07 | normal | Desvío con motivo | ADMINISTRADO, MESA | `hoja-de-ruta.spec.ts` |
| E2E-08 | normal | Expediente propio bloqueado | PROPIO | `hoja-de-ruta.spec.ts` |
| E2E-09 | normal | Contraseña incorrecta sin revelar qué dato falló | ninguna | `acceso.spec.ts` |
| E2E-10 | normal | Ruta protegida sin sesión lleva a ingresar | ninguna | `acceso.spec.ts` |
| E2E-11 | normal | Accesibilidad de portada, catálogo e ingreso | ninguna | `acceso.spec.ts` |
| E2E-12 | normal | Archivo que no es un PDF verdadero rechazado | ADMINISTRADO | `presentar-tramite.spec.ts` |
| E2E-13 | normal | Casilla del administrado sin infracciones de axe | ADMINISTRADO | `acceso.spec.ts` |
| E2E-14 | manual | Registro con el código de un solo uso del correo | ninguna | ver abajo |
| E2E-15 | manual | Recuperación de contraseña con el código del correo | ninguna | ver abajo |
| E2E-16 | manual | Pago con Mercado Pago en el entorno de pruebas del proveedor | ADMINISTRADO | ver abajo |

El pago con el simulador (T267), la presentación en representación (T246) y el reembolso (T323) siguen como tareas aparte y no entran en esta corrida.

## Qué se automatiza y por qué

El inicio de sesión pide DNI, contraseña y, para el personal, un código TOTP. La prueba calcula ese código con la clave base32 de la cuenta de prueba, igual que lo haría la aplicación autenticadora, así que no hace falta ningún acceso especial. El registro del administrado y la recuperación de contraseña envían un código de un solo uso por correo que una prueba no puede leer, y por eso son manuales. **No se agrega ninguna puerta trasera, cuenta fija ni modo de prueba a producción** para saltarse la autenticación.

## Preparación

1. Levante el stack con Aspire (API, Worker y la SPA de Vite) y deje creadas las cuentas del paso 5 de la preparación de `specs/002-tramites-pagos-derivacion/quickstart.md`. Para E2E-05 hace falta además una cuenta de Dirección que pueda aprobar y firmar.
2. Cree el archivo `web/.env.e2e`. Git lo ignora (regla `*.e2e` de `.gitignore`) y nunca se versiona ni se imprime. Use esta plantilla y complete los valores a mano.

```text
MPV_E2E_URL_BASE=http://losandes.mpv.localhost:5173
MPV_E2E_TRAMITE=Constancia de matrícula
MPV_E2E_ADMINISTRADO_DNI=
MPV_E2E_ADMINISTRADO_CLAVE=
MPV_E2E_ADMINISTRADO_TOTP=
MPV_E2E_MESA_DNI=
MPV_E2E_MESA_CLAVE=
MPV_E2E_MESA_TOTP=
MPV_E2E_RESPONSABLE_DNI=
MPV_E2E_RESPONSABLE_CLAVE=
MPV_E2E_RESPONSABLE_TOTP=
MPV_E2E_DIRECCION_DNI=
MPV_E2E_DIRECCION_CLAVE=
MPV_E2E_DIRECCION_TOTP=
MPV_E2E_PROPIO_DNI=
MPV_E2E_PROPIO_CLAVE=
MPV_E2E_PROPIO_TOTP=
```

   El trámite de `MPV_E2E_TRAMITE` debe ser gratuito y su ruta va de mesa de partes a Secretaría y de ahí a Dirección. `MPV_E2E_ADMINISTRADO_TOTP` es opcional.

3. Chromium de Playwright ya está instalado.

## Comandos

Desde `web/`.

```powershell
# Todos los escenarios automatizados
npm run e2e

# Un archivo
npm run e2e -- acceso.spec.ts
npm run e2e -- presentar-tramite.spec.ts
npm run e2e -- hoja-de-ruta.spec.ts
npm run e2e -- notificar-casilla.spec.ts

# Un escenario por su identificador
npm run e2e -- -g "E2E-05"

# Evaluar el criterio de aprobación con el informe de la última corrida
npm run e2e:criterio

# Prueba del evaluador del criterio (no necesita el stack)
npm run e2e:criterio:prueba
```

`npm run e2e` deja el informe completo en `web/test-results/resultados.json` (ignorado por git, porque el registro de un fallo puede citar lo que la prueba escribió). `npm run e2e:criterio` imprime cada escenario con su estado, guarda la evidencia en `docs/evidencias/e2e/criterio.json`, que solo lleva identificadores y estados, y termina con código distinto de cero si el criterio no se cumple. Para el informe en HTML de Playwright, `npm run e2e -- --reporter=html`.

Para reunir la evidencia, ejecute la corrida completa **una sola vez** con todas las variables y luego `npm run e2e:criterio`, y comparta la salida de ese último comando. No pegue el contenido de `.env.e2e` ni capturas que muestren las claves.

## Escenarios manuales

| Id | Pasos | Resultado esperado |
|----|-------|--------------------|
| E2E-14 | Abra `/registro`, complete DNI, nombres, correo y contraseña, lea el código de seis dígitos en el correo (o en `/dev/mensajes` en desarrollo) y escríbalo | La casilla queda creada y la sesión inicia. Un código equivocado se rechaza con un mensaje claro |
| E2E-15 | Abra `/olvide-contrasena`, escriba el DNI o el correo, lea el código del correo y fije una contraseña nueva | La respuesta es la misma exista o no la cuenta, la contraseña nueva funciona y la anterior no |
| E2E-16 | Con las credenciales de prueba de Mercado Pago de la institución, presente un trámite con costo y pague en la página del proveedor | El navegador vuelve a `/pago/retorno`, el estado cambia solo por el aviso firmado del proveedor y el expediente pasa a revisión |

Registre en este archivo la fecha y el resultado de cada uno cuando se hagan.

## Lo que no se pudo comprobar

- En extremo a extremo la prueba es el entregable: no hay código de producción nuevo que esperar en rojo. Las pruebas de esta enmienda **no se vieron fallar ni pasar** contra el stack. Antes de la entrega solo se comprobó que compilan con `tsc` y que Playwright las lista (13 pruebas). El evaluador del criterio sí se probó con `node --test`, con las pruebas vistas en rojo antes de escribirlo.
- Los textos y los nombres accesibles de E2E-03, E2E-05, E2E-09, E2E-10 y E2E-12 se tomaron del código de las pantallas, no de una ejecución. Si una pantalla cambió una etiqueta o el flujo de la ruta del trámite incluye un paso que la prueba no recorre (por ejemplo un visto bueno intermedio), la prueba falla en ese paso y hay que ajustarla.
