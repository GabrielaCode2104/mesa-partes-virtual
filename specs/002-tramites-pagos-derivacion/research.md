# Investigación técnica: Módulo 2 — Trámites TUPA, pagos y derivación de expedientes

**Fecha**: 2026-12-01 | **Especificación**: [spec.md](./spec.md) | **Plan**: [plan.md](./plan.md) | **Base**: [research.md del módulo 1](../001-instituciones-auth-casilla/research.md)

Este documento resuelve las incógnitas técnicas del plan del módulo 2. Cada decisión indica qué se eligió, por qué y qué alternativas se descartaron. **Reutiliza sin cambios** las decisiones del módulo 1: API en el mismo origen servida por el Worker (R-01), institución por subdominio con filtros globales de EF Core y RLS (R-02), sesión de servidor y protección CSRF (R-03), cifrado de sobre AES-256-GCM con claves por institución e índices ciegos (R-05), mensajería con bandeja de salida (R-08), R2 (R-09), HybridCache (R-10), limitación de solicitudes (R-11), auditoría sin datos personales (R-12), Hangfire (R-13), calendario institucional (R-18), observabilidad sin datos personales (R-20) y mensajes y encabezado de RNF-16 y RNF-17. Aquí solo se documenta lo nuevo.

**Regla sobre paquetes** (`CLAUDE.md`, principio IX): este plan **no propone ningún paquete nuevo**, ni NuGet ni npm (ver R-216). Nada se instala.

## Índice

- R-201 Integración con Mercado Pago Checkout Pro: cliente propio o SDK oficial
- R-202 Webhook: firma `x-signature`, consulta del pago, idempotencia y `external_reference`
- R-203 Credenciales de Mercado Pago por institución
- R-204 Número de expediente correlativo sin huecos ni duplicados
- R-205 Almacenamiento y cifrado de adjuntos y respuestas en R2
- R-206 Constancias: HTML imprimible, código de verificación y huella SHA-256
- R-207 Máquina de estados, hoja de ruta y concurrencia
- R-208 Cómputo de plazos en días hábiles, suspensión y recálculo
- R-209 Trabajos de Hangfire
- R-210 Simulador local de webhooks y túnel de Cloudflare para la demostración
- R-211 Firma electrónica simple
- R-212 Notificación en la casilla y acuse automático
- R-213 Bandejas, autorización y rendimiento
- R-214 Datos del beneficiario y regla del propio expediente
- R-215 Enmienda cruzada: `horario_con_tramites_activos`
- R-216 Paquetes y herramientas
- R-217 Frontend
- R-218 Estrategia de pruebas
- R-219 Conservación de datos del módulo 2
- R-220 Rótulo «TUPA» o «Tarifario» según el tipo de institución (confirmado)
- R-221 Yape y medios de pago de Checkout Pro: cómo se prueban y qué limitaciones documenta Mercado Pago
- R-222 **Enmienda P111**: migración de la API de Preferences a la API de Orders de Checkout Pro (vigente sobre R-201 a R-203 y R-221)
- R-227 **Enmienda 24 (P156)**: despliegue de la API en Render por el bloqueo de la cuenta de Azure (vigente sobre R-01, R-05, R-17 y R-23 del módulo 1 y sobre R-209)
- R-228 **Enmienda 25 (P157)**: correo con Resend y SMS con Twilio en el entorno desplegado (vigente sobre R-08 del módulo 1 en lo que toca a los clientes HTTP)
- R-229 **Enmienda 26 (P158)**: la creación de la orden de Mercado Pago no se reintenta en el cliente HTTP, remitente del correo en `correo.mesadepartesvirtual.win` y número remitente de Twilio como alternativa al *Messaging Service* (vigente sobre R-201 y R-228 en lo que toca a esos puntos)
- R-230 **Enmienda 28 (P162)**: el navegador ajusta el logotipo (512 × 512 px) antes de subirlo y el servidor informa cada causa de rechazo por separado
- R-231 **Enmienda 29 (P163)**: el rechazo de Twilio se registra con su código numérico de error y el estado HTTP (precisa R-228 en lo que toca a los fallos del SMS)
- R-232 **Enmienda 30 (P164)**: canal SMS configurable, códigos de verificación solo por correo, celular de contacto opcional y reglas de la web generadas de la misma lista que el dominio (vigente sobre R-06 y R-08 del módulo 1 y sobre R-228 en lo que toca al SMS)
- R-242 **Enmienda 40 (P177)**: documentación de entrega (README, escalabilidad y resumen de pruebas), alcance diferido del chatbot y limitaciones conocidas
- R-241 **Enmienda 39 (P176)**: el legajo muestra «Reemplazado» (FR-339) y E2E-05 sigue el flujo real de la ruta sembrada sin cambiarla
- R-240 **Enmienda 38 (P175)**: el nombre accesible de los enlaces de la bandeja empieza con su texto visible (WCAG 2.5.3) y se cierra T300 con las correcciones de prueba pendientes
- R-239 **Enmienda 37 (P173)**: ejecución de T300 y T519 contra el stack local de Aspire con datos ficticios, orden de las pruebas y reglas de seguridad de la corrida
- R-238 **Enmienda 36 (P172)**: el tiempo agotado del cliente se trata como resultado desconocido en el sondeo del pago, para que solo el reloj de 60 segundos cierre la espera.
- R-237 **Enmienda 35 (P170)**: diagnóstico de solo lectura de «Mi cuenta» del superadministrador en producción (500 por una consulta de institución en el ámbito de plataforma), navegación de regreso y tiempo máximo de carga; se lee al final del archivo
- R-236 **Enmienda 34 (P168)**: escenarios numerados de extremo a extremo con su criterio de aprobación, umbrales de k6 por escenario y decisiones sobre el inicio de sesión y el límite de solicitudes; se lee al final del archivo
- R-235 **Enmienda 33 (P167)**: sello de firma estampado sobre la última página del PDF entregable, primera derivación desde mesa de partes cuando el primer paso de la ruta es otra oficina, y diagnóstico del documento interno que aparece como resultado; se lee al final del archivo
- R-234 **Enmienda 32 (P166)**: diagnósticos de solo lectura (404 del personal y cierre de sesión), biblioteca de PDF para el entregable firmado (PDFsharp 6.2.4 MIT más QuestPDF), tipos de documento, legajo, flujo por instancias y decisiones de la enmienda; se lee antes de R-233 en el archivo
- R-233 **Enmienda 31 (P165)**: los fallos del almacenamiento de documentos se registran con estado, código y bucket y responden `503 almacenamiento_no_disponible`; textos legales v1 sin celular, un formateador de fechas por capa, contrato estricto del primer administrador y correos sin dos puntos (precisa R-205 y R-232)

---

## R-201 Integración con Mercado Pago Checkout Pro: cliente propio o SDK oficial

> **Enmienda P111 (2026-12-01)**: la aplicación de Mercado Pago se creó con la API de **Orders** de Checkout Pro porque el panel advierte que la API de Preferences «será descontinuada pronto». Donde este documento habla de preferencias, `GET /v1/payments/{id}` o `POST /v1/payments/{id}/refunds`, **vale R-222**: crear una orden (`POST /v1/orders`), consultar la orden (`GET /v1/orders/{id}`) y reembolsarla (`POST /v1/orders/{id}/refund`). La comparación de cliente propio contra SDK no cambia.

El sistema solo usa tres llamadas a la API de Mercado Pago: crear una **orden** (`POST /v1/orders`), consultar una **orden** (`GET /v1/orders/{id}`) y pedir un reembolso (`POST /v1/orders/{id}/refund`), más la validación de credenciales al guardarlas (`GET /users/me`, que R-222 deja por verificar). El monto, la moneda (soles) y la referencia los fija el servidor (FR-216 a FR-218).

| Criterio | A: cliente HTTP tipado propio | B: SDK oficial `mercadopago-sdk` (NuGet) |
|----------|-------------------------------|------------------------------------------|
| Dependencias nuevas | Ninguna: `HttpClient` tipado, `System.Text.Json` y `Microsoft.Extensions.Http.Resilience`, que el repositorio ya usa | Un paquete nuevo (2.12.1 según su perfil de NuGet, objetivo .NET 6 o superior, licencia MIT según su documentación) con sus dependencias; versiones anteriores dependían de `Newtonsoft.Json`, que el proyecto ya fija a 13.0.4 por Hangfire. No se verificó la lista de dependencias de la 2.12 |
| Credenciales por institución | Cada llamada lleva el token de la institución en el encabezado `Authorization`; no hay estado global | El SDK expone una configuración global de credenciales (`MercadoPagoConfig`); con varias instituciones hay que pasar las credenciales en cada llamada con opciones de solicitud, y un descuido usaría el token de otra institución |
| Seguridad | Superficie mínima y revisable; sin serializadores ni telemetría ajenos; el token solo existe en el cliente tipado | Más código de terceros ejecutándose con el token; actualizaciones frecuentes que revisar |
| Validación de la firma del webhook | Se implementa en Domain en unas 30 líneas con `HMACSHA256` y `CryptographicOperations.FixedTimeEquals`, con pruebas unitarias | El SDK trae utilidades según los resultados consultados, pero habría que adaptarlas a varios secretos y a pruebas sin red |
| Pruebas | `IPasarelaDePagos` con un adaptador falso y un `HttpMessageHandler` de prueba: pruebas deterministas y sin red | Los tipos concretos del SDK son difíciles de reemplazar: igual habría que envolverlo en un puerto |
| Mantenimiento | Si Mercado Pago cambia un campo, se ajusta un DTO; la API de pagos es estable | Se delega el seguimiento de la API a un tercero, pero hay que actualizar el paquete y probar el cambio |
| Cobertura de la API | Solo lo que se usa (4 llamadas) | Toda la API, de la que no se usa casi nada |

**Decisión: opción A, cliente HTTP tipado propio** (`ClienteMercadoPago`, en Infrastructure, detrás del puerto `IPasarelaDePagos` de Application). **Justificación**: son cuatro llamadas, no hay paquete nuevo que aprobar, el token por institución viaja explícito en cada llamada (sin estado global que pueda mezclar instituciones, principio II), la firma del webhook queda cubierta por pruebas unitarias y toda la integración se prueba sin red. **Alternativa descartada**: el SDK oficial, por añadir una dependencia y una configuración global de credenciales poco compatible con el modelo multiinstitucional, sin quitar la necesidad de envolverlo en un puerto.

**Detalles del cliente**

- `HttpClient` con `Microsoft.Extensions.Http.Resilience` (tiempo de espera de 8 s, reintentos con *jitter* solo en operaciones idempotentes, cortacircuitos). Los reembolsos y las órdenes se envían con el encabezado `X-Idempotency-Key` (el identificador interno del reembolso o del pago), para que un reintento no duplique el efecto. **Enmienda 26 (P158, R-229)**: configurar las opciones `MercadoPago-standard` no quitaba los reintentos del `POST`; el cliente reemplaza el manejador de ServiceDefaults por uno propio que no reintenta los métodos no idempotentes.
- La **orden** lleva: `type = online`, `processing_mode = manual`, `total_amount` con dos decimales, una sola partida (`items`: nombre del trámite, `unit_price` igual al total, cantidad 1), `external_reference` del intento de pago (R-222), `expiration_time` de 24 horas (`P1D`) y, en `config.online`, `success_url`, `failure_url` y `pending_url` hacia la interfaz (`/pago/retorno`) con `auto_return = approved`. La moneda **no viaja** en el cuerpo: la fija la cuenta y se comprueba al consultar (`currency = PEN`). La URL de notificación **no viaja** en la orden: se configura en el panel de Mercado Pago de cada institución (R-222). **No lleva** datos personales del solicitante ni del beneficiario (minimización, Ley 29733): el pagador los escribe en la página de Mercado Pago.
- Para Perú, la moneda es el sol y se espera `site_id = MPE`; al guardar las credenciales se comprueba (R-203). La disponibilidad de medios de pago en Perú y las tarjetas de prueba se verifican en el sandbox al implementar (riesgo registrado en el plan).
- Los códigos de estado de Mercado Pago se traducen a los cuatro estados del spec: `approved` a aprobado; `pending`, `in_process`, `authorized` e `in_mediation` a pendiente; `rejected` y `cancelled` a rechazado; `refunded` a reembolsado; `charged_back` se trata como aprobado con la marca `requiere_revision` (no hay un estado propio en el spec). **Con Orders, la tabla vigente es la de R-222.**

---

## R-202 Webhook: firma `x-signature`, consulta del pago, idempotencia y `external_reference`

**Endpoint**: `POST /pagos/notificaciones/mercadopago`, en el mismo origen de cada institución. Mercado Pago llama a `https://{subdominio}.mesadepartesvirtual.win/api/pagos/notificaciones/mercadopago`; el Worker lo reenvía como cualquier otra ruta y la institución sale del `Host` (R-01, R-02), no de un dato que elija quien llama. Es público (sin sesión) y exento de la verificación CSRF de R-03 (no lo llama un navegador): su seguridad es la firma.

**Validación de la firma** (**enmienda P111: la documentación de Orders no publica la plantilla; lo siguiente es la plantilla de Mercado Pago para pagos y queda por confirmar en el sandbox antes de usar el modo real, ver R-222**):

1. Leer el encabezado `x-signature`, que trae `ts=<marca>,v1=<hash>`.
2. Armar la plantilla `id:{data.id};request-id:{x-request-id};ts:{ts};`, donde `data.id` sale de la **cadena de consulta** (no del cuerpo) y `x-request-id` del encabezado. Si un valor falta, se omite de la plantilla; si `data.id` es alfanumérico se usa en minúsculas (según la documentación; se comprueba en el sandbox).
3. Calcular `HMAC-SHA256` en hexadecimal con el **secreto de webhook de esa institución** y comparar con `v1` en **tiempo constante** (`CryptographicOperations.FixedTimeEquals`).
4. Rechazar con `401` si falta algún encabezado, el formato no es el esperado o la firma no coincide. Si `ts` está fuera de una tolerancia de **±5 minutos** respecto del reloj del servidor, rechazar también (repetición de un mensaje capturado). *La documentación consultada no fija una tolerancia; los 5 minutos son una decisión del proyecto y la unidad de `ts` (segundos o milisegundos) se confirma en el sandbox; el código acepta ambas por su magnitud.*
5. Un rechazo no consulta ni modifica nada y deja un evento de auditoría `pago.webhook_rechazado` sin datos del cuerpo, con límite de solicitudes por origen para que no se pueda llenar la tabla de auditoría.

**Consulta de la orden** (FR-219; enmienda P111): con una firma válida, el servidor **no confía en el cuerpo** del mensaje. Con el `data.id` (identificador de la **orden**) consulta `GET /v1/orders/{id}` usando el token de la institución y comprueba:

- `external_reference` corresponde a un expediente de **esta** institución;
- `total_amount` es igual al monto del pago pendiente guardado (comparación decimal exacta con dos decimales) y `currency` es `PEN`;
- el modo coincide: la notificación trae `live_mode` y el pago guarda su modo; un pago de producción no se aplica a credenciales de prueba ni al revés (la consulta de la orden no documenta ese campo);
- recién entonces se traduce el estado (R-201) y se aplica la transición.

Si algo no coincide, el pago **no se aprueba**: se marca `requiere_revision`, se registra el evento con resultado `discrepancia` y se audita (escenario 5 de la historia 3).

**Respuestas**: `200` cuando el evento se aplicó, ya se había aplicado (duplicado), se ignoró de forma segura (tipo de evento que no es de pago, referencia de otra institución o desconocida; **sin revelar si existe**, FR-254) o se rechazó por discrepancia; `401` si la firma no es válida; `503` si la API de Mercado Pago no respondió, para que el proveedor reintente (escenario 11) y sin cambiar nada. Plazos de reintento del proveedor: se confirman en la documentación vigente al implementar (no se asume un valor).

**Idempotencia** (principio IV, FR-221), por capas:

1. `eventos_pago` guarda cada notificación válida con una clave única `(institucion_id, orden_id, x_request_id)`; la repetición exacta de un mensaje se detecta con `INSERT ... ON CONFLICT DO NOTHING` y responde `200` sin más.
2. La **transición del pago** es una actualización condicionada, `UPDATE pagos SET estado = 'aprobado' ... WHERE id = @id AND estado <> 'aprobado'`, dentro de una transacción con bloqueo de la fila del pago (`FOR UPDATE`). Solo la ejecución que cambia una fila (1 fila afectada) aplica los **efectos**: pasar el expediente a revisión y arrancar su plazo, emitir la constancia de pago, escribir el movimiento de la hoja de ruta y publicar los avisos en la bandeja de salida. Un mensaje distinto (otro `x-request-id`) para el mismo pago ya aprobado cambia 0 filas y no repite nada.
3. Un **segundo pago aprobado** para un expediente que ya tiene uno (dos pagos distintos del mismo expediente) se registra como pago aprobado con `requiere_reembolso` y aparece en «Pagos por reembolsar» (caso límite del spec).
4. Un pago aprobado de un expediente archivado se registra sin reabrirlo y dispara FR-265 (avisos y lista de reembolso).
5. Una prueba de integración envía el mismo webhook 10 veces, en paralelo, y comprueba: un pago aprobado, un cambio de estado, una constancia de pago, un conjunto de avisos (SC-203).

**`external_reference`** (FR-218; enmienda P111): identifica el **intento de pago** con el formato `p{uuid sin guiones}` (33 caracteres, dentro del límite de 64 de Orders). Cada intento crea una fila en `pagos` y una **orden** nueva; la fila de `pagos` apunta al expediente, así que la referencia queda ligada de forma única al expediente de la institución. Como Orders no tiene `metadata`, la referencia es lo único que viaja con la orden; la consulta debe devolverla igual y, si no coincide, el pago no se aprueba. La orden misma se guarda como `orden_id`.

**Redirección del navegador** (FR-220): `config.online.success_url`, `failure_url` y `pending_url` llevan a `/pago/retorno`; la pantalla ignora los parámetros de la consulta (`status`, `payment_id`) y pregunta al servidor `GET /expedientes/{id}/pagos/estado`, que solo lee el estado guardado.

**Red de seguridad sin aprobar fuera del webhook**: un trabajo (R-209) detecta pagos «pendiente» de más de 30 minutos y los marca `requiere_revision` para que el administrador de la institución los contraste (historia 11, P2). **No aprueba por sí mismo**: la confirmación sigue siendo solo por webhook (FR-219).

**Alternativas descartadas**: confiar en el estado del cuerpo del mensaje (permite falsificación si se filtra el secreto o se omite la validación); confiar en la redirección del navegador (explícitamente prohibido); procesar el webhook en un trabajo de Hangfire (agrega una demora y un segundo punto de fallo; el procesamiento es corto y ya es idempotente, y Mercado Pago reintenta ante un `503`).

---

## R-203 Credenciales de Mercado Pago por institución

- Tabla `credenciales_pago` (una fila por institución): `access_token` y `webhook_secret` **cifrados** con el sobre de la institución (R-05), modo (`prueba` o `produccion`), `token_fin` (últimos 4 caracteres, para mostrar «termina en ····4f2a»; no es secreto útil), fecha de verificación y quién las cambió. Con RLS y filtro global como el resto.
- **Nunca se devuelven**: la API solo informa si están configuradas, el modo y `token_fin` (pantalla 51). Los campos de la interfaz usan el mismo patrón de mostrar y ocultar de RNF-15 y no se guardan en el navegador.
- **Verificación al guardar**: el servidor llama `GET /users/me` con el token, comprueba que responde y que `site_id` es `MPE`; si no, rechaza el guardado con `credenciales_pago_invalidas` sin guardar nada (pantalla 51, estado «credenciales inválidas»). El secreto del webhook solo se puede comprobar con un primer evento; se avisa que se valida al recibir el primero.
- **Sin credenciales** (`pagos_no_habilitados`): crear un pago responde con un mensaje claro y no se crea ninguna orden (escenario 12).
- **Rotación**: guardar de nuevo reemplaza la fila. Los pagos pendientes con las credenciales anteriores pueden fallar al consultarse (caso límite del spec): quedan `requiere_revision` y se avisa al administrador. Todo cambio se audita (`credenciales_pago.actualizadas`) sin valores.
- **Desarrollo y pruebas**: credenciales de prueba de Mercado Pago en User Secrets o en la tabla cifrada de la base de desarrollo; nunca en el código ni en el repositorio (principio III). En producción, la clave que cifra la tabla es la DEK de la institución protegida por Key Vault (desde la enmienda 24, P156, mientras la API corra en Render, por la clave maestra de la variable de entorno secreta, R-227); el token no se guarda en Key Vault porque es por institución y cambia con ella.

**Alternativa descartada**: guardar el token de cada institución como secreto individual de Key Vault: obliga a crear y rotar secretos desde la aplicación con permisos de escritura, cosa que el módulo 1 evita deliberadamente (el backend solo lee secretos).

---

## R-204 Número de expediente correlativo sin huecos ni duplicados

**Requisito** (FR-210): `AAAA-NNNNNN`, único por institución y año, sin repetir ni saltar números por concurrencia, con el año calculado en `America/Lima`.

| Opción | Huecos | Duplicados | Observaciones |
|--------|--------|------------|---------------|
| `MAX(numero) + 1` | No | **Sí** bajo concurrencia | Descartada |
| Secuencia de PostgreSQL por institución y año | **Sí**: una transacción revertida consume el número | No | Exige crear secuencias dinámicas; descartada por los huecos |
| Bloqueo consultivo (`pg_advisory_xact_lock`) y `MAX + 1` | No | No | Funciona, pero depende de recordar el bloqueo en cada camino |
| **Tabla de contadores con actualización atómica** | **No**: el incremento está en la misma transacción que el expediente | No | Elegida |

**Decisión**: tabla `contadores_expediente(institucion_id, anio, ultimo)` con clave primaria `(institucion_id, anio)`. El número se toma dentro de la **misma transacción** que inserta el expediente:

```sql
INSERT INTO contadores_expediente (institucion_id, anio, ultimo)
VALUES (@inst, @anio, 1)
ON CONFLICT (institucion_id, anio)
DO UPDATE SET ultimo = contadores_expediente.ultimo + 1
RETURNING ultimo;
```

La fila del contador queda bloqueada hasta confirmar o revertir: dos presentaciones simultáneas de la misma institución y año se **serializan** y reciben números consecutivos; si la transacción se revierte, el incremento también, así que **no hay huecos**. Instituciones distintas o años distintos usan filas distintas y no se bloquean entre sí (escenario 3 de la historia 2). Una restricción única `(institucion_id, anio, numero)` en `expedientes` es la red de seguridad.

**Cómo se mantiene corta la transacción**: el bloqueo dura lo que dura la transacción de presentación, por eso **todo lo lento ocurre antes**: la validación y el cifrado de los adjuntos y su subida a R2 se hacen en el paso de adjuntar (R-205), contra un borrador. La transacción final solo inserta el expediente, la copia congelada del trámite, el beneficiario, mueve los adjuntos del borrador, escribe movimiento y constancia y publica los avisos: unas pocas filas, del orden de milisegundos. Con la carga prevista (decenas de presentaciones por hora por institución) la serialización no es un problema; el año se obtiene del `IReloj` en `America/Lima`, de modo que a las 00:00 del 1 de enero el contador cambia de fila.

**Idempotencia del envío** (FR-212): el cliente envía una clave de solicitud (`Idempotency-Key`, UUID). Una restricción única `(institucion_id, solicitante_id, clave_solicitud)` hace que un reintento o doble clic devuelva el **mismo expediente** (`200`) en lugar de crear otro; el borrador se elimina al presentarse, así que la clave se guarda en el expediente.

**Pruebas obligatorias**: 50 presentaciones concurrentes de una institución producen los números 1 a 50 sin huecos; dos instituciones empiezan ambas en `2026-000001`; una transacción forzada a fallar no consume número; el cambio de año.

---

## R-205 Almacenamiento y cifrado de adjuntos y respuestas en R2

**Decisión**

- **Puerto** `IAlmacenDeDocumentos` en Application; adaptador de R2 en Infrastructure con el SDK de S3 que ya se usa para los logotipos (`AWSSDK.S3`, ya aprobado). Un **bucket privado distinto** del de logotipos (`mpv-documentos`), sin dominio público ni URL firmadas: los documentos contienen datos personales y se entregan siempre a través de la API (cada descarga se autoriza).
- **Clave de objeto**: `instituciones/{institucion_id}/expedientes/{expediente_id}/{adjunto_id}` (para borradores, `.../borradores/{borrador_id}/{adjunto_id}`). El nombre no contiene datos personales ni el nombre original del archivo.
- **Cifrado en la aplicación antes de subir** con **AES-256-GCM** y el mismo cifrado de sobre del módulo 1 (R-05): la DEK de la institución (versión activa), nonce aleatorio de 96 bits y datos asociados `institucion|adjuntos|contenido|{adjunto_id}`; el valor guardado tiene el mismo formato `versión | id_de_clave | nonce | texto_cifrado | etiqueta`. Un objeto copiado a otra institución o a otro adjunto no descifra. R2 además cifra en reposo, pero eso no sustituye el cifrado propio (el proveedor no ve el contenido en claro).
- **Por qué un solo bloque GCM sin partir el archivo**: el límite es de 5 MB por archivo (PA-05); caben en memoria y GCM autentica todo el contenido, así que no hay corrupción silenciosa. Con más tamaño habría que cifrar por tramos; no hace falta.
- **Metadatos**: el nombre original del archivo se guarda **cifrado** en la base (puede contener el nombre de una persona); también `tipo_contenido` detectado, `tamano` y `sha256` del contenido en claro (para la huella de la firma y para comprobar integridad). El hash del contenido en claro no es dato personal.
- **Validación** (FR-209, igual que R-09 pero con otros formatos): el formato se decide por la **firma de bytes**, nunca por la extensión ni el `Content-Type` declarado: PDF (`25 50 44 46 2D`, «%PDF-»), JPEG (`FF D8 FF`) y PNG (`89 50 4E 47 0D 0A 1A 0A`). Se rechazan archivos vacíos, de más de 5 MB, la décima primera pieza de un expediente o el que supere los 20 MB en total, con el mensaje que dice el formato y el límite (escenarios 4, 5 y 16 de la historia 2). La lectura se hace con un tope de bytes (no se confía en `Content-Length`), para que un archivo mayor no se cargue entero en memoria. No se escanea con antivirus (suposición del spec).
- **Descarga**: `GET` autorizado que descifra y envía el contenido con `Content-Type` fijado por el servidor según el formato detectado, `Content-Disposition: attachment`, `X-Content-Type-Options: nosniff` y `Cache-Control: no-store`. Quién puede descargar: el solicitante del expediente y el personal con acceso según rol y área (R-213). Cada descarga queda en la auditoría (`adjunto.descargado`, FR-252).
- **Borradores y huérfanos**: los adjuntos se suben a un **borrador** de presentación (R-204); un trabajo diario (R-209) elimina borradores de más de 24 horas con sus objetos y reconcilia objetos huérfanos (subidos sin fila en la base por un fallo entre ambos pasos). El orden es subir primero y guardar la fila después: un fallo deja un objeto huérfano que el trabajo limpia, nunca una fila que apunte a nada.
- **Documento de respuesta** (FR-239, PA-09): lo sube el personal en PDF con las mismas reglas y el mismo cifrado; su `sha256` se calcula al subirlo, y **se recalcula** sobre el contenido descifrado vigente cuando el director firma (FR-246, historia 6 escenario 4). Reemplazar la respuesta crea un adjunto nuevo y deja el anterior en la hoja de ruta; una respuesta ya firmada no se reemplaza (escenario 5).
- **Subida desde el navegador**: `multipart/form-data` al API (no directo a R2), con progreso mediante `XMLHttpRequest` (la interfaz no necesita paquetes nuevos). El tamaño máximo se aplica también en el límite de cuerpo de la solicitud.
- **Desarrollo y pruebas (decisión del 2026-12-01)**: los documentos se guardan en un **almacén local cifrado**, igual que los logotipos del módulo 1 (`AlmacenDeDocumentosLocal`, carpeta `.dev-datos/documentos` que ya ignora Git, con el mismo cifrado AES-256-GCM y los mismos datos asociados), y las pruebas usan un almacén en memoria. La elección entre el almacén local y el de R2 es de configuración, como en los logotipos. El adaptador de R2 se escribe contra el mismo puerto y se prueba con un cliente S3 falso; **crear el bucket privado de R2 y verificarlo con credenciales reales es una tarea manual de la fase de despliegue** y no bloquea ningún corte.

**Alternativas descartadas**: URLs prefirmadas de R2 para subir y descargar (ahorran ancho de banda del API, pero el cifrado propio exige pasar por la aplicación, y las URL filtradas darían acceso a quien las tenga); cifrado solo del lado del servidor de R2 (el proveedor vería el contenido); guardar los archivos en la base de datos (tamaño y costo en Neon gratuito, R-23); una DEK por documento envuelta con la de la institución (permitiría borrar criptográficamente un documento, pero duplica la gestión de claves sin un requisito que lo pida).

---

## R-206 Constancias: HTML imprimible, código de verificación y huella SHA-256

**Qué hay que emitir** (FR-211, FR-225, FR-244): tres tipos de constancia (presentación, pago y notificación) con número de expediente, fecha y hora, institución, trámite o monto según el tipo, y un código de verificación; sin datos personales.

| Criterio | PDF generado en el servidor | **HTML imprimible en la interfaz** |
|----------|-----------------------------|------------------------------------|
| Paquetes nuevos | Sí (una biblioteca de PDF). QuestPDF tiene una licencia comunitaria con condiciones; iText es AGPL; PDFsharp es MIT pero es un paquete más a aprobar | **Ninguno** |
| Accesibilidad (WCAG 2.1 AA) | Hay que etiquetar el PDF | El HTML ya cumple con la interfaz |
| Estilo del lienzo (RNF-14) | Se rehace en otro motor | Se reutilizan los componentes de sello y filete |
| Descarga | Archivo | «Imprimir o guardar como PDF» con la hoja de estilos de impresión A4 |

**Decisión: HTML imprimible.** La constancia es un **registro** (`constancias`) y una **vista** de la interfaz con una hoja de estilos `@media print` para A4; el botón de la pantalla 48 dice «Imprimir o guardar como PDF» y usa la impresión del navegador. No se genera ningún archivo en el servidor y no se agregan paquetes. Si más adelante se exigiera un PDF firmado y sellado, bastaría un adaptador nuevo detrás de un puerto; no es un requisito del spec (la firma digital acreditada es trabajo futuro, FR-247).

**Código de verificación** (FR-244): 12 caracteres del alfabeto base32 de Crockford (sin `I`, `L`, `O` ni `U`) generados con un generador criptográfico, mostrados en tres grupos de cuatro (por ejemplo `K7QM-2XPA-H5TD`): 60 bits de entropía, **no secuenciales** y sin relación con el número de expediente (escenario 5 de la historia 10). Único por `(institucion_id, codigo)`. La página pública de verificación (P2) consulta por institución (del `Host`) y por código, con el límite de solicitudes de R-11 y una respuesta idéntica ante cualquier código inexistente.

**Huella SHA-256** (FR-246 aplica a la firma; aquí es la integridad de la constancia): `contenido_hash = SHA-256` de una representación canónica y estable del contenido de la constancia (JSON con las claves en orden fijo: tipo, número de expediente, fecha y hora UTC, identificador de la institución, nombre del trámite, monto y moneda si es un pago, y el código). Se guarda en la fila y se muestra abreviado en la constancia; permite comprobar que el contenido no cambió. La página de verificación pública muestra solo el tipo, el número de expediente, la fecha y hora y la institución (sin datos personales).

**Cuándo se emiten**: la de presentación, en la transacción de presentación (R-204); la de pago, en la transacción que aprueba el pago (R-202); la de notificación, al depositar la respuesta (R-212). Cada una se deposita en la casilla del solicitante como documento.

---

## R-207 Máquina de estados, hoja de ruta y concurrencia

- **Transiciones en Domain**: una tabla de transiciones permitidas (estado de origen, acción, rol, estado de destino) versionada con el código, con pruebas unitarias exhaustivas (FR-232). Está en el modelo de datos (`data-model.md`). Una transición no permitida responde `409 transicion_no_permitida` y deja un evento de auditoría.
- **Hoja de ruta** = tabla `movimientos`, de **solo inserción** (el rol `mpv_app` no tiene `UPDATE` ni `DELETE`, como `auditoria`, R-12), con secuencia por expediente `(expediente_id, secuencia)` única. Cada movimiento guarda actor (nulo para el sistema), rol, de qué área o persona a cuál, acción, estado anterior y nuevo, comentario cifrado, marca de desvío y motivo del desvío.
- **Concurrencia** (FR-238): `expedientes.version` (entero) con **control optimista**. Cada comando del personal envía la versión que vio; la actualización es `UPDATE ... SET version = version + 1 WHERE id = @id AND version = @version`; si no cambia ninguna fila, responde `409 conflicto_de_estado` («el expediente ya cambió»). Con dos personas que actúan a la vez, solo una prospera (escenario 8 de la historia 5, escenarios de conflicto de las pantallas 56 y 57).
- **Quién actúa**: cada comando verifica rol, área (el responsable de área solo mueve expedientes de su área) y la **regla del propio expediente** (R-214).
- **Plazos y suspensión**: las observaciones y las subsanaciones son movimientos que además abren y cierran filas de `observaciones` (R-208).
- **Archivo automático**: el sistema actúa como actor nulo (`sistema`) y el movimiento lo declara (escenario de FR-258).

---

## R-208 Cómputo de plazos en días hábiles, suspensión y recálculo

**Servicio de Domain** `CalculadoraDePlazos`, una función pura que recibe el instante inicial, los días, el calendario (el puerto `ICalendarioInstitucional` del módulo 1, R-18) y devuelve el vencimiento. Sin acceso a datos: se prueba con calendarios armados en memoria.

**Regla** (FR-241, FR-242; la convención de cómputo es una decisión de diseño sujeta a validación legal, ver riesgos del plan):

1. **Inicio**: si el instante cae dentro del horario de un día hábil, el cómputo empieza en ese instante; si cae fuera (noche, fin de semana, refrigerio entre tramos o día inhábil), empieza en el **siguiente momento hábil** (`ProximaHoraHabil` del calendario).
2. **Día cero**: es el día de calendario (en `America/Lima`) del instante de inicio. **No se cuenta**: el plazo corre desde el día hábil siguiente, como en el procedimiento administrativo general.
3. **Vencimiento**: el N-ésimo día hábil después del día cero, al **cierre del último tramo de atención de ese día** (hora de cierre de su último tramo). Ejemplo: pago aprobado el martes 1 de diciembre a las 10:20 con 5 días hábiles y el 8 de diciembre inhábil: cuentan el 2, 3, 4, 7 y 9; vence el 9 a las 17:00.
4. **Por vencer** (FR-256): el expediente está «por vencer» desde el inicio del día del vencimiento (el umbral por defecto es el último día hábil); se guarda `por_vencer_desde` para que las bandejas lo calculen con una comparación de columnas, sin trabajo en segundo plano. Está «vencido» si ya pasó `vence_en` y no está resuelto, notificado ni archivado.
5. **Inicio del plazo del expediente** (PA-03): gratuito, desde la presentación; con costo, desde la aprobación del pago.

**Suspensión por observación** (FR-243, FR-263): al observar, se guardan los días hábiles **completos** que quedan hasta el vencimiento (`dias_restantes`), contados después del día cero de la observación, que es el día del siguiente momento hábil igual que al reanudar (enmienda 19: observar y subsanar sin tiempo hábil de por medio no cambia el vencimiento), el plazo se marca suspendido y se abre una fila en `observaciones`. Al subsanar, el vencimiento se recalcula desde el momento de la subsanación con esos días restantes (misma regla, día cero incluido). Cada suspensión y reanudación es un movimiento de la hoja de ruta. Se admiten varias observaciones: cada una tiene su propio plazo de subsanación (`plazo_subsanacion_dias`, configurable por institución, por defecto 2, calculado con la misma calculadora) y su propia suspensión; el plazo total no cuenta los períodos suspendidos.

**Vencimiento de la subsanación**: no hay archivo automático (el spec lo deja como acción de una persona, historia 4 escenario 5): al pasar `plazo_subsanacion_hasta` la observación figura «vencida» (derivado en lectura) y aparece en la pestaña «Observados» de mesa de partes con la acción «Archivar como no presentado».

**Recálculo** (FR-257): cuando el administrador de la institución cambia el horario o agrega un día inhábil futuro, el caso de uso publica un trabajo `RecalcularVencimientos(institucion_id)` (argumentos solo con el identificador). El trabajo recalcula los vencimientos de los expedientes abiertos y no vencidos en lotes, conserva el valor anterior en un movimiento `plazo_recalculado` y no toca los vencidos. El calendario se lee con HybridCache (`cal:{institucion_id}`, R-10), que se invalida al cambiar la configuración.

**Aviso del tercer día y archivo por falta de pago** (FR-258): se calculan con la misma calculadora a partir del inicio de la presentación (3 y 5 días hábiles) y se guardan en el expediente (`aviso_pago_en`, `archivo_pago_en`); el barrido de R-209 los ejecuta.

**Pruebas**: tabla de casos (horario con refrigerio, viernes a las 18:00, feriado en medio, suspensión y reanudación, cambio de horario) como pruebas unitarias del dominio con un `IReloj` fijo.

---

## R-209 Trabajos de Hangfire

Se reutiliza la infraestructura del módulo 1 (R-13): almacenamiento en el esquema `hangfire`, argumentos solo con identificadores, contexto de institución establecido explícitamente antes de abrir la conexión, idempotencia y barrido con `FOR UPDATE SKIP LOCKED`. **No se programa un trabajo por expediente** (a escala cero, R-23, los trabajos retrasados corren al volver el tráfico); se usa el patrón de **barrido** de P025.

| Trabajo | Frecuencia | Qué hace | Idempotencia |
|---------|------------|----------|--------------|
| `BarridoDeExpedientes` (por institución activa) | cada 10 minutos | (1) Avisos del tercer día hábil: expedientes `pendiente_pago` con `aviso_pago_en` vencido y sin aviso enviado: deposita el aviso en la casilla y publica correo y SMS (FR-258). (2) Archivo automático: `pendiente_pago` con `archivo_pago_en` vencido: movimiento `archivado` a nombre del sistema (FR-258). (3) Recordatorios de subsanación (cierre próximo, FR-215) y de lectura a vencer de los cinco días hábiles (FR-251) | Cada paso marca su columna (`aviso_pago_enviado_en`, `recordatorio_enviado_en`) en la misma transacción que publica los mensajes; el barrido toma solo filas pendientes |
| `RecalcularVencimientos(institucion_id)` | a pedido, al cambiar horario o días inhábiles | Recalcula los vencimientos abiertos (R-208) | Recalcular dos veces da el mismo resultado |
| `RevisarPagosPendientes` | cada 30 minutos | Marca `requiere_revision` los pagos pendientes de más de 30 minutos; **no aprueba nada** (R-202) | La marca es idempotente |
| `LimpiarBorradores` | diario | Elimina borradores de más de 24 horas y sus objetos de R2; reconcilia objetos huérfanos | Eliminar lo ya eliminado no hace nada |
| Envío de mensajes (módulo 1) | continuo | Entrega correo y SMS de la bandeja de salida con reintentos; el módulo 2 solo publica mensajes nuevos | Ya definido en el módulo 1 |

**Alertas de vencimiento**: no son un trabajo; se derivan al leer con `por_vencer_desde` y `vence_en` (R-208).

**Escala a cero y Neon**: igual que en el módulo 1 (R-23): con réplicas mínimas 0 el barrido corre al volver el tráfico y no a su hora; un aviso del tercer día o un archivo puede retrasarse hasta la siguiente solicitud. Es aceptable en el entorno de pruebas y se anota como límite conocido; en producción se fijarán réplicas mínimas 1 para este trabajo (decisión del despliegue, T137). **Enmienda 24 (P156)**: en Render, el plan gratuito apaga el servicio tras 15 minutos sin solicitudes y tiene el mismo efecto que las réplicas mínimas 0; la instancia de pago no se apaga y reemplaza a la réplica mínima de T317 (R-227).

**Panel**: sin cambios (solo en desarrollo o detrás de la plataforma con segundo factor, R-13).

---

## R-210 Simulador local de webhooks y túnel de Cloudflare para la demostración

**Tres entornos** (PA-10, FR-224, FR-262):

1. **Pruebas automatizadas y CI**: un adaptador **falso** del puerto (`PasarelaDePagosSimulada`) y un **firmador de webhooks** de prueba que genera mensajes con la firma válida (y también con firma inválida, repetidos, con `ts` antiguo y con referencia, monto o moneda distintos). No necesita red ni dirección pública. Las pruebas de integración con Testcontainers lo usan para ejercitar el endpoint real, desde la firma hasta los efectos (SC-203).
2. **Desarrollo local sin conexión**: el mismo adaptador simulado más una **página de pago simulada** y un endpoint de simulación, **solo en `Development`** (mismo patrón del buzón `/dev/mensajes` del módulo 1): `GET /dev/mercadopago/checkout/{ordenId}` muestra una página con «Aprobar», «Rechazar» y «Dejar pendiente», y al elegir envía al propio endpoint de webhook un mensaje **con firma válida** firmado con el secreto de la institución de desarrollo. Así el recorrido completo (presentar, pagar, aprobar, constancia de pago) se ejecuta sin cuenta de Mercado Pago. El modo se elige con `MercadoPago:Modo` = `Simulado` | `Prueba` | `Produccion`.
3. **Demostración en vivo y despliegue**: Mercado Pago **real en modo de prueba** (credenciales y tarjetas de prueba) y un túnel de Cloudflare.

**Garantía (FR-262)**: el adaptador simulado, los controladores `/dev/mercadopago/*` y el firmador solo se registran cuando el entorno es `Development` o `Testing`; si `MercadoPago:Modo` es `Simulado` en cualquier otro entorno, **la aplicación no arranca**. Una prueba de integración comprueba que en el entorno de producción esas rutas devuelven `404` y que el endpoint real rechaza todo mensaje sin firma válida. NetArchTest verifica que el simulado no es alcanzable desde el registro de producción.

**Túnel para la demostración en vivo** (`cloudflared`): Mercado Pago debe poder llamar a la dirección de notificación, así que el backend local necesita una dirección pública. Los *quick tunnels* (`cloudflared tunnel --url http://localhost:{puerto}`) no necesitan cuenta ni dominio, pero entregan un nombre aleatorio `*.trycloudflare.com` **distinto en cada ejecución**, sin garantía de disponibilidad y con un tope de 200 solicitudes simultáneas (según la documentación de Cloudflare consultada el 2026-12-01); sirven para pruebas y demostraciones. Un *named tunnel* da un nombre estable en una zona propia, pero exige que el DNS esté en Cloudflare.

**Decisión**: para la demostración se mantiene la **misma topología que producción** (R-01): Mercado Pago llama a `https://{subdominio}.mesadepartesvirtual.win/api/pagos/notificaciones/mercadopago`, que atiende el **Worker**, y el Worker reenvía al backend. Para la demostración, el origen del Worker (su variable de configuración del backend) apunta a la dirección del túnel de `cloudflared` que expone la API local; el secreto de origen sigue siendo el de producción de prueba. Así el backend sigue resolviendo la institución por el `Host` reenviado y no hace falta ninguna ruta especial. Mientras el Worker no esté desplegado (T088, planificado), la demostración usa el modo simulado. El *quick tunnel* basta si la dirección se vuelve a configurar en cada ensayo; el *named tunnel* es preferible si se quiere probar un día antes sin reconfigurar. Una guía paso a paso queda en `quickstart.md`.

**Alternativas descartadas**: `ngrok` u otro túnel de terceros (otra cuenta y otro proveedor; Cloudflare ya es parte de la plataforma); un endpoint de webhook sin firma en desarrollo (un camino que no debe existir jamás en producción y que ensayaría algo distinto de lo que se evalúa).

---

## R-211 Firma electrónica simple

FR-246 y FR-247: la firma es un **registro interno**, no una firma digital con certificado acreditado.

- Tabla `firmas`: expediente, adjunto de la respuesta firmado, firmante (usuario), `firmado_en`, resultado (`aprobado` o `denegado`), motivo cifrado (obligatorio al denegar) y `sha256` del documento **recalculado en el momento de firmar** sobre el contenido descifrado vigente (la firma de un documento anterior nunca se aplica a uno nuevo, escenario 4 de la historia 6). Solo inserción.
- **Verificación posterior** (escenario 9): una función de Domain recalcula el SHA-256 del documento guardado y lo compara con el de la firma; si no coincide, el sistema muestra «posible alteración» y deja la auditoría `firma.alteracion_detectada` (pantalla 58, estado «documento alterado»). La comprobación se hace al abrir el expediente firmado y al notificar.
- La firma exige la sesión del director con segundo factor ya activo (R-03) y que el director **no sea el solicitante ni el beneficiario** (R-214).
- Devolver un expediente firmado para corregirlo (FR-234) conserva la firma anterior en la hoja de ruta y exige una nueva al volver a firmar.
- La interfaz **no presenta** la firma como digital: el texto dice «firma electrónica simple» y recuerda que la firma con certificado acreditado es trabajo futuro (FR-247).

---

## R-212 Notificación en la casilla y acuse automático

- Tabla `notificaciones_casilla`: la respuesta (y también los avisos del sistema que se muestran en «Avisos»: aviso del tercer día, pago recibido con expediente archivado) depositada en la casilla del **solicitante** (R-214), con `depositada_en`, `surte_efecto_en`, `primera_lectura_en` (acuse automático, PA-12), `plazo_confirmacion_hasta` y el estado de los avisos de correo y SMS.
- **Ley 31736** (FR-249 a FR-251): al notificar, se calcula `surte_efecto_en` con `ICalendarioInstitucional`: si el instante está dentro del horario de un día hábil, es ese instante; si no, la **primera hora del siguiente día hábil**. La constancia de notificación (R-206) lo dice. El plazo de cinco días hábiles para confirmar la recepción se calcula con la calculadora (R-208) desde `surte_efecto_en`.
- **Avisos**: se escriben en la bandeja de salida del módulo 1 (correo y SMS) **en la misma transacción** que el depósito; si el envío falla, el depósito se mantiene y el reintento es el de R-08 (escenario 5 de la historia 7). El estado de cada aviso se muestra al personal (pantalla 59, «aviso no entregado»). En desarrollo, los avisos llegan al buzón `/dev/mensajes`.
- **Lectura**: `POST /casilla/notificaciones/{id}/abrir` registra la primera lectura de forma idempotente (`UPDATE ... WHERE primera_lectura_en IS NULL`); la lectura repetida no cambia el valor. No hay botón de confirmación.
- La casilla del módulo 1 pasa de contadores en cero a datos reales (`GET /casilla` se amplía en este módulo, no se cambia su contrato existente).
- Un administrado **no puede leer** notificaciones de otro: autorización por titular (el filtro global y RLS cubren la institución, la consulta cubre la persona).

---

## R-213 Bandejas, autorización y rendimiento

- **Roles** (módulo 1, FR-024): mesa de partes, responsable de área, director y administrador de la institución. Una bandeja por rol; el controlador solo expone el endpoint, la autorización por rol y área está en Application. El administrado solo ve sus expedientes.
- **Visibilidad por rol**: mesa de partes ve los expedientes «en revisión» y «observados» de su institución; el responsable de área, los derivados a su área o a él y los que tiene en atención; el director, «para aprobación y firma». El resto del personal con acceso a la hoja de ruta de un expediente es el que lo tuvo en su recorrido.
- **Rendimiento** (RNF-22: 5 000 expedientes en menos de 2 s): consultas paginadas (25 por página) con índices `(institucion_id, estado, area_actual_id, vence_en)` y `(institucion_id, estado, por_vencer_desde)`; el orden es por vencimiento más próximo y número, columnas **no cifradas**. Los nombres del solicitante y del beneficiario están cifrados y no se ordenan en la base: se descifran solo para la página mostrada (R-05, `data-model.md` del módulo 1).
- **Alertas** (FR-256): conteos por institución con consultas agregadas sobre `por_vencer_desde` y `vence_en`, cacheados con HybridCache durante 60 s por institución (`alertas:{institucion_id}`, sin datos personales) e invalidados por los cambios de estado.
- **Filtros de seguridad**: toda consulta incluye el filtro global de institución y RLS; el cruce con el área del personal se hace en la consulta, no después de traer filas.

---

## R-214 Datos del beneficiario y regla del propio expediente

- **Solicitante y beneficiario** (FR-268 a FR-273): el solicitante es la cuenta dueña de la casilla; el beneficiario es una fila `beneficiarios` (una por expediente): `nombres` **[C]**, `dni` **[C]**, `dni_idx` **[I]**, situación (`estudiante` con `grado`, o `exalumno` con `anio_egreso`) y `relacion` (`propio`, `padre`, `madre`, `apoderado`). Para trámites «para mí», el beneficiario es el propio solicitante (se copian sus datos y la relación es `propio`; `dni_idx` coincide con el de la cuenta).
- **Cifrado** con el sobre de la institución (R-05), con los mismos datos asociados `institucion|tabla|columna|fila`. El DNI tiene índice ciego para poder compararlo (sin descifrar) con el del personal.
- **Validación**: DNI de 8 dígitos solo por formato (FR-012 del módulo 1, sin RENIEC); en una representación, el DNI del beneficiario no puede ser el del solicitante (escenario 19 de la historia 2): se compara por índice ciego; mensaje claro.
- **No se pide copia del DNI** (FR-271, Decreto Legislativo 1246: artículo 5, literal a, según resoluciones del Indecopi, texto exacto por confirmar en El Peruano). El editor de requisitos del TUPA **advierte sin bloquear** cuando el texto menciona el DNI (decisión aprobada en P092): la advertencia se calcula en la interfaz y se confirma en el servidor, que la devuelve como un aviso no bloqueante en la respuesta al guardar (`advertencias`).
- **Regla del propio expediente** (FR-240): antes de cualquier comando del personal (atender, derivar, observar, aprobar, firmar, notificar, archivar), el caso de uso compara el `dni_idx` de la cuenta del actor con el del solicitante **y** con el del beneficiario del expediente (mismo índice de la institución); si coincide, responde `403 expediente_propio` y audita `expediente.acceso_denegado_propio`. Un administrado que además es personal no recibe ninguna bandeja con ese expediente.
- **Visibilidad**: el solicitante ve los datos del beneficiario que él mismo registró; el personal ve ambos con el DNI parcialmente oculto (`4•••••78`) en las bandejas y la hoja de ruta. La verificación pública y los registros no incluyen ninguno de estos datos (R-20).
- **Lista de verificación** (FR-266): una fila por requisito condicional que corresponda, más «Relación con el estudiante verificada con los registros de la institución» cuando el trámite es en representación; los resultados quedan en `verificaciones_requisito` y en la hoja de ruta.

---

## R-215 Enmienda cruzada: `horario_con_tramites_activos`

**Regla** (FR-264, enmienda 11 del spec del módulo 1): `PUT /admin/horario` rechaza dejar a la institución sin ningún tramo mientras exista al menos un trámite del TUPA activo.

**Problema de capas**: el módulo 1 no conoce los trámites (son del módulo 2) y Application no puede depender de un módulo posterior. **Decisión**: un **puerto** `IConsultaDeTramitesActivos` declarado en Application del módulo 1 (`Administracion`), con una implementación por defecto que devuelve una lista vacía, y la implementación real en Infrastructure del módulo 2 (consulta con el filtro global y RLS). El caso de uso `ActualizarHorario` lo invoca solo cuando el horario nuevo no tiene tramos. Las dependencias siguen la regla de capas y el módulo 1 sigue compilando sin el módulo 2.

**Contrato** (`contracts/openapi.yaml`, operación `actualizarHorario`, que **amplía** la del módulo 1):

- Respuesta `409` con `application/problem+json`, `codigo = horario_con_tramites_activos` y un campo adicional `tramitesActivos` (hasta 20 elementos con `id` y `nombre`) más `totalTramitesActivos`. El `detail` es un mensaje en lenguaje simple que lista los trámites y dice qué hacer, por ejemplo: «No se guardó el horario porque la institución tiene trámites activos que lo necesitan para contar sus plazos. Desactive primero estos trámites y vuelva a intentarlo: Constancia de estudios, Certificado de estudios…» (RNF-16, pantalla 26).
- El código y la forma siguen el patrón `ultimo_administrador` del módulo 1 (FR-028 y FR-029, enmienda 7): una operación rechazada **no cambia nada**, no cierra sesiones y queda en la auditoría con resultado `fallo` y el código como motivo (`horario.actualizacion_rechazada`).

**Condición de carrera** (activar un trámite al mismo tiempo que se vacía el horario): los dos casos de uso toman el mismo **bloqueo consultivo de transacción** `pg_advisory_xact_lock(hashtextextended('horario:' || institucion_id, 0))` antes de comprobar y escribir; así uno espera al otro y el segundo ve el efecto del primero. Complementa FR-260: la activación de un trámite también falla si no hay horario (`horario_requerido`, pantalla 49, estado «sin horario»).

**Pruebas**: integración (409 con y sin trámites activos; el horario se puede vaciar cuando no queda ninguno; la lista de afectados no incluye trámites de otra institución), la prueba de concurrencia, y una prueba de arquitectura que confirma que Application del módulo 1 no referencia tipos del módulo 2.

---

## R-216 Paquetes y herramientas

**Resultado: ningún paquete nuevo, NuGet ni npm.** Todo lo que el módulo necesita ya está aprobado y en `Directory.Packages.props` o `web/package.json`:

| Necesidad | Solución con lo ya aprobado |
|-----------|-----------------------------|
| Cliente de Mercado Pago | `HttpClient` tipado + `Microsoft.Extensions.Http.Resilience` 10.11.1 (R-201) |
| Firma del webhook, hashes, códigos aleatorios | `System.Security.Cryptography` (HMAC-SHA256, SHA-256, `RandomNumberGenerator`) |
| Almacenamiento de documentos | `AWSSDK.S3` 4.1.2 (R-205) |
| Cifrado de documentos | El sobre AES-256-GCM del módulo 1 (R-05) |
| Trabajos | Hangfire 1.8.25 y `Hangfire.PostgreSql` 1.21.1 (R-209) |
| Validación | FluentValidation 12.2.0 |
| Caché | `Microsoft.Extensions.Caching.Hybrid` 10.11.1 |
| Constancias | HTML y CSS de impresión (R-206); desde la enmienda 11, además, la descarga en PDF con QuestPDF 2026.9.2 (R-224) |
| Simulador | Código propio de pruebas y de `Development` (R-210); sin paquete |
| Interfaz | Los de `web/package.json` (React 19, React Router, TanStack Query, React Hook Form, Zod, openapi-fetch); la subida con progreso usa `XMLHttpRequest` |
| Pruebas | xUnit v3, `Microsoft.AspNetCore.Mvc.Testing`, Testcontainers, NetArchTest, Coverlet, Playwright, axe (los del módulo 1) |

**Herramienta externa que se usa pero no se instala en el repositorio**: `cloudflared`, solo en la máquina de quien hace la demostración, documentada en el `quickstart.md`; su licencia es Apache-2.0 (según el proyecto de Cloudflare; no se verificó el texto en esta sesión). No es una dependencia del proyecto.

**Paquetes evaluados y no propuestos**

| Paquete | Versión consultada | Licencia | Motivo del descarte |
|---------|--------------------|----------|---------------------|
| `mercadopago-sdk` | 2.12.1 | MIT (según la documentación del SDK) | Configuración global de credenciales incompatible con varias instituciones, dependencia nueva y necesidad de envolverlo igual (R-201) |
| Biblioteca de PDF (QuestPDF, PDFsharp, iText) | no consultada | Comunitaria con condiciones, MIT, AGPL | El HTML imprimible cubre el requisito sin dependencias (R-206). **Revisado en la enmienda 11**: la observación 24 pide el PDF y se aprobó QuestPDF 2026.9.2 (R-224) |

Si más adelante hiciera falta alguno, se propondrá con versión exacta, licencia y motivo y se esperará la aprobación antes de instalarlo (`CLAUDE.md`).

---

## R-217 Frontend

- **Áreas nuevas** en `web/src/areas/`: `administrado/` suma `tramites` (catálogo, detalle), `presentacion` (¿para quién?, adjuntar, declarar y enviar), `pago` (resumen, en curso, resultado, retorno), `expedientes` (casilla con solicitudes, avisos y documentos; seguimiento; subsanar; notificación; constancia); `institucion/` suma `tupa` (lista, formulario), `pagos` (credenciales y pagos por reembolsar); y una nueva área `personal/` con las bandejas (mesa de partes, área, dirección), el expediente con su hoja de ruta, verificar y derivar, observar, aprobar y firmar, y notificar.
- **Presentación en cuatro pasos** (principio VII: máximo cinco): elegir trámite, ¿para quién?, adjuntar y declarar y enviar (pantallas 38, 60, 39 y 40). El estado del borrador vive en el servidor; si la persona recarga, retoma.
- **Estados de interfaz**: cada pantalla implementa los estados vacío, cargando, error y éxito del lienzo; los errores mueven el foco al mensaje (RNF-16).
- **Cliente de la API** generado desde `contracts/openapi.yaml` con `openapi-typescript` (ya en el proyecto, cuyo script `api:generar` hoy apunta al contrato del módulo 1: una tarea lo extenderá a ambos archivos); TanStack Query para datos; **subida con progreso** con `XMLHttpRequest`.
- **Constancia imprimible**: la hoja de estilos `@media print` (A4, sin menú ni botones) se aplica a una ruta de la constancia (R-206).
- **Reglas heredadas**: `CampoDeContrasena` en los campos de credenciales de pago (RNF-15); encabezado institucional (RNF-17); tokens de diseño (RNF-14). Ningún secreto de pago se guarda en el almacenamiento del navegador.
- **Textos**: el rótulo «TUPA» o «tarifario» depende del tipo de institución (R-220).

---

## R-218 Estrategia de pruebas

Mismos niveles y umbrales que el módulo 1 (R-16; principio V): xUnit, integración con Testcontainers (PostgreSQL real, necesario para RLS), NetArchTest, Playwright con axe, cobertura de líneas de al menos 90 % por grupo (Domain y Application; Infrastructure y Api).

| Tema | Pruebas obligatorias |
|------|----------------------|
| Plazos | Unitarias de `CalculadoraDePlazos` con calendarios de prueba (refrigerio, fuera de horario, feriados, suspensión, recálculo) y del cálculo de `surte_efecto_en` (SC-206) |
| Máquina de estados | Unitarias exhaustivas de la tabla de transiciones y de la regla del propio expediente |
| Webhook | Firma válida, inválida, ausente, con `ts` antiguo; plantilla con y sin `x-request-id`; consulta con referencia, monto o moneda distintos; falla de la API (`503`); el mismo evento 10 veces en paralelo (SC-203); segundo pago del mismo expediente; pago de expediente archivado; la redirección no cambia nada (SC-202, SC-204) |
| Monto | El contrato no acepta monto, moneda ni trámite en la creación del pago (prueba del esquema del contrato y de integración) |
| Número de expediente | 50 presentaciones concurrentes sin huecos, año nuevo, dos instituciones independientes, reversión sin consumir número |
| Aislamiento (SC-207) | Lectura y escritura cruzada por la API, `IgnoreQueryFilters` con RLS, SQL directo, variable ausente, para **cada tabla nueva**; además, el webhook de una institución con la firma de otra devuelve rechazo sin datos |
| Adjuntos | Firma de bytes (extensión mentirosa), tamaño, cantidad, cifrado (el objeto de R2 no contiene el texto en claro), descarga autorizada y rechazada, AAD (un adjunto copiado no descifra) |
| Datos personales | Revisión de registros y trazas de todos los escenarios en busca de DNI, nombres y tokens de prueba, incluidos los del beneficiario y las credenciales (SC-007) |
| Contrato | Linter de OpenAPI (el del módulo 1) y la regla que impide datos personales y tokens en rutas y consulta |
| Extremo a extremo (Playwright) | Los flujos críticos de la constitución: **presentar un trámite** (para sí mismo y en representación), **pagar** con el simulador (aprobado, rechazado y repetido), **notificar** en la casilla con la constancia; además, derivación completa hasta la firma y observación con subsanación |
| Accesibilidad | axe sobre las pantallas 37 a 60 |
| Rendimiento | Prueba de humo de k6 de las bandejas con 5 000 expedientes (la herramienta ya está aprobada en el módulo 1) |
| Arquitectura | NetArchTest: Application del módulo 1 no referencia tipos del módulo 2; el adaptador simulado y las rutas `/dev/*` no son alcanzables desde el registro de producción; ningún acceso directo a Mercado Pago fuera del adaptador; ninguna referencia a MediatR ni AutoMapper |

---

## R-219 Conservación de datos del módulo 2

Valores **provisionales**, a validar con asesoría legal antes de producción (como R-21):

| Dato | Conservación propuesta |
|------|------------------------|
| Expedientes, hoja de ruta, firmas, constancias y notificaciones | 10 años desde el archivo (los documentos administrativos de una institución educativa suelen conservarse más que los datos de acceso) |
| Documentos adjuntos y de respuesta (R2) | Mientras exista el expediente |
| Borradores de presentación y sus archivos | 24 horas |
| Pagos y eventos de pago | 10 años (soporte contable de la institución) |
| Credenciales de pago | Hasta que la institución las reemplace o se desactive su integración |
| Contadores de expediente | Permanente (no son datos personales) |
| Beneficiarios | Con el expediente |
| Auditoría del módulo | 5 años, como R-21 |

Los derechos de acceso, rectificación, cancelación y oposición siguen sin flujo propio (diferido, R-21).

---

## R-220 Rótulo «TUPA» o «Tarifario» según el tipo de institución (confirmado)

El módulo 1 distingue instituciones públicas (que usan TUPA) y privadas (que usan tarifario) en el campo `tipo` (data-model del módulo 1, `instituciones`). El spec del módulo 2 habla de «TUPA» en todos los casos. **Decisión confirmada al aprobar el plan (2026-12-01)**: un **solo catálogo** (`tramites`) sirve a ambos tipos de institución; el rótulo que ve la persona es **«TUPA»** en las instituciones públicas y **«Tarifario»** en las privadas, según el campo `tipo` de la institución (FR-274). Los textos legales que citan el TUPA solo se muestran a las públicas. No cambia el modelo ni las reglas; el lienzo muestra siempre «TUPA» y el rótulo se resuelve en la interfaz a partir del tipo que ya entrega `GET /institucion/actual`.

---

## R-221 Yape y medios de pago de Checkout Pro: cómo se prueban y qué limitaciones documenta Mercado Pago

**Decisión de la persona responsable (2026-12-01)**: Checkout Pro de Mercado Pago Perú ya ofrece al pagador tarjeta de crédito o débito, cuenta de Mercado Pago y **Yape**, sin integración adicional. Por eso el sistema **no distingue el medio de pago** (FR-216): crea la misma preferencia, recibe el mismo webhook y consulta el mismo pago; solo guarda el tipo de medio que devuelve la consulta (`pagos.medio_pago`, por ejemplo `credit_card`, `debit_card` o `account_money`), **sin datos de tarjeta ni el celular o el código (OTP) de Yape**, que el pagador escribe en la página de Mercado Pago. La pantalla 41 anuncia «Puede pagar con tarjeta o Yape».

> **Enmienda P111**: con la API de Orders, la documentación leída de Checkout Pro Orders **no menciona Yape**; Yape aparece solo bajo Checkout API (vía Orders), con otro flujo (token del celular y OTP). Si Yape no aparece en la página de pago de Checkout Pro Orders, el sistema ofrece tarjeta y cuenta de Mercado Pago y se registra como limitación (R-222, tarea T276).

**Qué documenta Mercado Pago** (páginas de Mercado Pago Developers Perú consultadas el 2026-12-01; la lectura de la segunda página fue parcial y por eso lo que no se pudo verificar en el texto se marca como pendiente):

- **Yape en Checkout Pro**: la página de configuración de pagos de Mercado Pago Perú para Adobe Commerce ([payment-configuration](https://www.mercadopago.com.pe/developers/es/docs/adobe-commerce/payment-configuration)) indica que, con Checkout Pro, se puede ofrecer pago con **tarjeta de crédito o débito, cuenta de Mercado Pago y Yape**, y que los clientes pueden pagar aunque no tengan cuenta de Mercado Pago. Es una página de la extensión para Adobe Commerce, no del flujo con preferencias que usa este módulo: respalda la decisión de la persona responsable pero **no sustituye la verificación en el sandbox** con nuestra propia preferencia (tarea manual del corte 3).
- La documentación **específica de Yape** está bajo **Checkout API (Payments API)**, donde el pago se crea con el medio `yape`, un token generado con el celular y un código de un solo uso de 6 dígitos de la aplicación de Yape. Esa página **no menciona Checkout Pro**; con Checkout Pro el celular y el código los pide la página de Mercado Pago y el sistema no los toca.
- **Tope por transacción**: el monto máximo de un pago con Yape lo configura el propio usuario en su aplicación de Yape (S/ 500, S/ 900 o S/ 2 000, según la página). Los costos del TUPA son de decenas de soles, muy por debajo; un trámite con un costo mayor al tope de quien paga no se podría pagar con Yape y esa persona elegiría otro medio.
- **Cuotas y tipo**: el pago con Yape es con débito y en una sola cuota (el ejemplo de respuesta de la página trae `debit_card`).
- **Estados**: un medio que no se acredita al instante deja el pago `pending`; el sistema ya lo maneja (estado «pendiente» y aprobación posterior por el mismo webhook, R-201 y R-202). La pantalla 43 tiene el estado «pago en proceso».
- **Reembolsos**: la página de Yape solo remite a las políticas generales de reembolso y cancelación y no detalla si `POST /v1/payments/{id}/refunds` admite pagos con Yape. **Pendiente de verificar en el sandbox** (tarea manual del corte 7). Si el proveedor rechaza un reembolso, el sistema ya lo trata como un fallo recuperable: el pago sigue en «Pagos por reembolsar», se conserva el motivo y se muestra el mensaje (FR-267, escenario 5 de la historia 13); no hay otro camino para devolver el dinero (enmienda 2 del spec).

**Cómo se prueban los pagos**

1. **Modo simulado** (desarrollo y CI, R-210): la página de pago simulada deja elegir el medio (tarjeta, cuenta de Mercado Pago o Yape) y el resultado (aprobado, rechazado o pendiente). Solo sirve para ensayar el efecto de `medio_pago` y de los estados; no prueba nada de Yape real.
2. **Modo `prueba` con Mercado Pago real**: credenciales de prueba de la aplicación y, según la guía de compras de prueba de Checkout Pro, **un usuario comprador de prueba distinto de la cuenta vendedora** (con su usuario y contraseña), y hacer la compra en una **pestaña de incógnito** para evitar errores por duplicidad de credenciales. Un medio de pago offline termina en estado pendiente, no aprobado.
3. **Yape en modo de prueba**: la documentación de Yape indica que, para probar, se usan credenciales de prueba, un código de un solo uso y **números de celular de prueba** que simulan éxito y distintos rechazos. **Los valores exactos (código y celulares) no se pudieron confirmar en esta sesión**: se toman de la página oficial en el momento de probar y no se copian aquí. Una de las páginas indica además que las integraciones con Checkout Bricks no admiten cuentas de prueba (no es el caso de este módulo, que usa Checkout Pro).
4. **Inconsistencia documentada**: algunas guías indican operar en el entorno de producción con credenciales ficticias y usar `init_point` (no `sandbox_init_point`); otras muestran el flujo con cuentas de prueba. Con Orders la dirección de pago es `checkout_url` (R-222); que se devuelva en modo de prueba se confirma en el sandbox y se anota aquí.

**Limitaciones y riesgos**: (a) la disponibilidad de Yape en Checkout Pro, el tope por transacción y los reembolsos con Yape son datos por verificar en el sandbox; (b) el modo de prueba no cubre todo el comportamiento de producción; (c) el tope de Yape lo fija cada pagador, no la institución. Ninguna de estas limitaciones cambia el diseño: el flujo de pago, el webhook y los reembolsos son iguales para cualquier medio.

**Fuentes consultadas**: [configuración de pagos de Mercado Pago Perú para Adobe Commerce (Checkout Pro con tarjeta, cuenta de Mercado Pago y Yape)](https://www.mercadopago.com.pe/developers/es/docs/adobe-commerce/payment-configuration), [Yape en Checkout API](https://www.mercadopago.com.pe/developers/es/docs/checkout-api-payments/integration-configuration/yape), [compras de prueba en Checkout Pro](https://www.mercadopago.com.pe/developers/es/docs/checkout-pro/integration-test/test-purchases) y [cuentas de prueba](https://www.mercadopago.com.pe/developers/es/guides/online-payments/checkout-pro/test-integration).

---

## R-222 Enmienda P111: API de Orders de Checkout Pro en lugar de Preferences

**Contexto**: al crear la aplicación en Mercado Pago, el panel advierte que la API de Preferences «será descontinuada pronto». La aplicación se creó con la API de Orders de Checkout Pro. Esta enmienda sustituye en R-201, R-202, R-203 y R-221 lo referido a preferencias y a la API de pagos. Nota de honestidad: la documentación pública de Orders leída el 2026-12-01 **no declara descontinuada** la API de Preferences y las muestra como dos caminos paralelos sin fechas; la advertencia consta solo en el panel de la persona responsable.

**Fuentes** (Mercado Pago Developers Perú, leídas el 2026-12-01; lo marcado «resumen» provino de un resumen de la página y no de su texto literal):
[crear orden de Checkout Pro](https://www.mercadopago.com.pe/developers/es/reference/online-payments/checkout-pro/create-order/post), [obtener orden](https://www.mercadopago.com.pe/developers/es/reference/online-payments/checkout-pro/get-order/get), [reembolsar orden](https://www.mercadopago.com.pe/developers/es/reference/online-payments/checkout-pro/refund-order/post), [guía de creación](https://www.mercadopago.com.pe/developers/es/docs/checkout-pro-orders/create-order), [reembolsos y cancelaciones](https://www.mercadopago.com.pe/developers/es/docs/checkout-pro-orders/refunds-cancellations), [notificaciones](https://www.mercadopago.com.pe/developers/es/docs/checkout-pro-orders/notifications), [estados de la orden](https://www.mercadopago.com.pe/developers/es/docs/checkout-pro-orders/payment-management/status/order-status), [compra de prueba con tarjeta](https://www.mercadopago.com.pe/developers/es/docs/checkout-pro-orders/integration-test/test-purchase-with-card), [Yape con Checkout API](https://www.mercadopago.com.pe/developers/es/docs/checkout-api-orders/integration-test/yape).

### Llamadas

| Operación | Llamada | Detalles verificados |
|-----------|---------|----------------------|
| Crear la orden | `POST https://api.mercadopago.com/v1/orders` | Encabezados `Authorization` (token **de la institución**) y `X-Idempotency-Key` obligatorio (1 a 128 caracteres; el identificador interno del pago). Cuerpo: `type = online`, `processing_mode = manual`, `total_amount` (texto, igual a la suma de `unit_price × quantity` de `items`, no puede ser cero), `external_reference` (máx. 64), `items`, `expiration_time` (ISO 8601, por ejemplo `P1D`) y `config.online` (`success_url`, `failure_url`, `pending_url`, `auto_return`). Sin la clave de idempotencia: `400`; clave repetida: `409 idempotency_key_already_used` |
| Respuesta de la creación | `201` | `id` (de la orden), `status`, `status_detail`, `external_reference`, `total_amount`, `currency` (`PEN`), `checkout_url` (**la dirección a la que se redirige al pagador**), `expiration_time`. El ejemplo de la guía mezcla `status = created` con `status_detail = accredited`: no se usa como regla |
| Consultar la orden | `GET https://api.mercadopago.com/v1/orders/{id}` | `status`, `status_detail`, `external_reference`, `total_amount`, `total_paid_amount`, `currency`, `transactions.payments[]` (`id`, `amount`, `status`, `status_detail`, `payment_method.id` y `.type`) y `transactions.refunds[]`. Errores: `404 order_not_found`, `429` con `Retry-After`. La respuesta de ejemplo **no trae `checkout_url`** |
| Reembolsar | `POST https://api.mercadopago.com/v1/orders/{id}/refund` | Total: cuerpo vacío; parcial: `transactions: [{id, amount}]` con el `id` del pago. Este sistema **solo reembolsa el total** (FR-227). `X-Idempotency-Key` obligatorio, respuesta `201`, plazo de **180 días** desde la aprobación. Errores útiles: `order_already_refunded`, `order_refund_already_in_process`, `refund_amount_exceeds`. Para medios que no son tarjeta, el dinero vuelve a la cuenta del pagador y hace falta saldo disponible. **No se confirma que Yape admita reembolsos** (queda para el sandbox) |
| Credenciales | `GET /users/me` | **No se volvió a verificar** con la documentación de Orders; se mantiene la comprobación de `site_id = MPE` y se confirma en el sandbox (T276) |

### Estados

La orden tiene `status` y `status_detail` (resumen de la página de estados). Traducción a los cuatro estados del spec, **en el servidor**:

| Orden (`status` / `status_detail`) | Estado del pago |
|------------------------------------|-----------------|
| `processed` / `accredited` | `aprobado` (único estado que hace avanzar el expediente) |
| `processed` / `partially_refunded` | `aprobado` con `requiere_revision` (este sistema no hace reembolsos parciales) |
| `created`, `action_required` (incluye `waiting_capture`), `processing` (`in_process`, `pending_review_manual`) | `pendiente` |
| `failed` (cualquier `status_detail`: `rejected_by_issuer`, `insufficient_amount`, `high_risk`, `bad_filled_card_data`, etc.) | `rechazado`, con el motivo en lenguaje simple |
| `canceled` (se escribe con una sola ele) | `rechazado` (cancelada o vencida sin pago) |
| `refunded` | `reembolsado` |

Un estado desconocido **no aprueba nada**: se trata como `pendiente` y se marca `requiere_revision`.

### Webhooks de órdenes

- **Configuración**: no hay `notification_url` en la orden. La URL se escribe en el panel de Mercado Pago, en **Webhooks** de la aplicación (entornos Prueba y Producción), con el tópico **«Order (Mercado Pago)»**. Cada institución tiene su propia aplicación, así que **la URL por institución** (`https://{subdominio}.mesadepartesvirtual.win/api/pagos/notificaciones/mercadopago`) se pega a mano en su panel; la pantalla «Pagos en línea» la muestra lista para copiar. Es una tarea manual de configuración por institución.
- **Mensaje** (resumen): `type = order`, `action` (se documenta `order.processed`; las demás acciones no aparecen en lo leído), `data.id` (identificador de la orden), con `data.id` y `type` también en la cadena de consulta. Encabezados `x-signature` (`ts=<marca>,v1=<hash>`) y `x-request-id`. El servidor **ignora de forma segura** (200) los tipos que no sean de órdenes y, ante cualquier acción de orden válida, **siempre consulta la orden**: no decide por el nombre de la acción.
- **Respuesta y reintentos** (resumen): `200` o `201` dentro de **22 segundos**; Mercado Pago reintenta con esperas crecientes (unos 15 minutos, luego horas y días). Un `503` nuestro provoca el reintento (escenario 11).
- **Firma**: la documentación de Orders **no publica la plantilla del manifiesto ni nombra la función hash** (solo «basada en HMAC»); el secreto es la **firma secreta** de la configuración de Webhooks (se muestra con «Revelar firma secreta» y se puede restablecer). Hasta confirmarlo en el sandbox, el sistema usa la **plantilla de Mercado Pago para pagos**, `id:{data.id};request-id:{x-request-id};ts:{ts};` con `HMAC-SHA256` en hexadecimal, comparación en tiempo constante y tolerancia de ±5 minutos (decisión del proyecto). **Esa plantilla es una suposición documentada, no un dato verificado**: no se habilita el modo `prueba` real sin la verificación de T276, y si el sandbox la contradice se abre otra enmienda. Ni la tolerancia, ni la unidad de `ts`, ni si `data.id` va en minúsculas figuran en lo leído.

### Cómo se prueba

- **Credenciales**: la API responde `401 invalid_credentials` y la documentación dice que **no hay credenciales de prueba para Orders**: se usan **usuarios de prueba** (cuentas de prueba de la aplicación) con las credenciales de esas cuentas. Los usuarios se crean en Tus integraciones, Cuentas de prueba; el comprador usa una pestaña de incógnito. Esto confirma la «inconsistencia documentada» de R-221 y se anota en T275.
- **Tarjetas**: el **nombre del titular** decide el resultado: `APRO` aprobado (documento 123456789), `OTHE` rechazo general (123456789), `CONT` pendiente, `FUND` importe insuficiente. Las tarjetas de la guía son Mastercard, Visa, American Express y débito Mastercard, **sin indicar el país**: se confirman en el sandbox de Perú. El resultado se verifica con `GET /v1/orders/{id}` o en Integraciones, Pagos de prueba.
- **Yape**: la guía de pruebas de Yape es de **Checkout API (vía Orders)**: número `111111111` aprobado, `111111112` a `111111118` rechazos distintos y código de un solo uso `123456`, **sin escenario «pendiente»**. La documentación leída de **Checkout Pro Orders no menciona Yape**. Lo que se hará: verificar en el sandbox si la página de Checkout Pro lo ofrece. **Si no lo ofrece, queda registrado como limitación** y el sistema opera con tarjeta y cuenta de Mercado Pago; pasar a Checkout API para Yape cambiaría la integración (token del celular generado en el navegador) y exigiría otra enmienda.

### Garantías que no cambian (principio IV)

El monto, la moneda y la referencia los fija el servidor; el cuerpo de la creación no acepta monto ni trámite del cliente; el pago solo se confirma por **webhook firmado más consulta de la orden** con referencia, monto y moneda coincidentes; la redirección del navegador se ignora; todo es idempotente y la transición del pago es condicionada; las credenciales por institución siguen cifradas y nunca se devuelven; el sistema nunca recibe datos de tarjeta, ni el celular ni el OTP de Yape; los reembolsos solo salen por Mercado Pago.

### Efectos en los artefactos

`data-model.md` (`pagos.preferencia_id` pasa a `orden_id`, `proveedor_pago_id` a `pago_proveedor_id`, y la clave de `eventos_pago` usa `orden_id`), `contracts/openapi.yaml` (descripciones de `iniciarPago` y del webhook, `data.id` como identificador de la orden y rutas `/dev/mercadopago/*` con `ordenId`), `plan.md` y `tasks.md` (T258, T259, T270, T275, T276, T277 y T325), y `spec.md` (FR-218 y escenarios 1 y 12 de la historia 3, que dicen «preferencia» y pasan a «orden»).

---

## R-223 Días hábiles y feriados nacionales (enmienda 9)

**Decisión**: un día hábil es de lunes a viernes, no es feriado nacional, no es día inhábil de la institución y la institución atiende ese día (FR-241 enmendado). Los feriados nacionales viven en Domain (`FeriadosNacionales`, función pura sin datos externos) y no se guardan en la base: son los mismos para todas las instituciones.

**Regla del catálogo**: fechas fijas del 1 de enero, 1 de mayo, 7 de junio, 29 de junio, 23 de julio, 28 y 29 de julio, 6 de agosto, 30 de agosto, 8 de octubre, 1 de noviembre, 8, 9 y 25 de diciembre, más el Jueves y el Viernes Santo, que se calculan desde el domingo de Pascua (algoritmo gregoriano anónimo, de Meeus, Jones y Butcher). Las pruebas fijan las fechas de 2026 (Jueves y Viernes Santo el 2 y el 3 de abril) y de 2027 (el 25 y el 26 de marzo), y los 16 feriados de cada año.

**Fuente**: la lista coincide con los feriados nacionales publicados para 2025 (Decreto Legislativo 713 y sus modificatorias, que agregaron el 7 de junio, el 23 de julio, el 6 de agosto y el 9 de diciembre). La persona responsable citó la Ley 31381 para el 8 y el 9 de diciembre. El número de cada ley modificatoria queda por confirmar en El Peruano y no se escribe en la interfaz. Si el Gobierno agrega o mueve un feriado, se cambia esta función con su prueba y el recálculo de FR-276 corrige los plazos abiertos en el siguiente despliegue.

**Alternativas descartadas**: (a) que cada institución registre los feriados, como decía el módulo 1, porque deja la corrección del plazo en manos de quien puede olvidarlo, que es lo que pasó en el recorrido; (b) una tabla de feriados en la base con una pantalla para mantenerla, porque agrega una pantalla de plataforma sin pedido; (c) un servicio externo de feriados, porque agrega una dependencia de red al cálculo, que hoy es una función pura.

**Días no laborables**: los días no laborables que decreta el Gobierno para el sector público no son feriados y cambian cada año. Se siguen registrando como días inhábiles de la institución (FR-031 del módulo 1).

**Plazos ya guardados**: tarea idempotente al arrancar (FR-276). Recorre las instituciones con su contexto (RLS), recalcula desde `inicio_plazo_en` los expedientes abiertos con plazo en curso y guarda solo los que cambian, con la auditoría `plazo.recalculado`. La regla nueva solo quita días hábiles, así que un vencimiento corregido nunca es anterior al guardado.

## R-224 Constancias en PDF generado por el servidor (aprobada con QuestPDF 2026.9.2, enmienda 11)

Pedido de la observación 24: «Descargar constancia en PDF» generado por el servidor. Versiones y licencias consultadas en NuGet el 03/12/2026. La persona responsable aprobó QuestPDF 2026.9.2 el 03/12/2026 (enmienda 11) y lo instala ella (T387).

| Librería | Versión propuesta | Publicada | Licencia | Costo | Observaciones |
|----------|-------------------|-----------|----------|-------|---------------|
| QuestPDF | 2026.9.2 | 12/11/2026 | Licencia QuestPDF Community (propia, no OSI) | Gratis para organizaciones con ingresos anuales menores a 1 millón de dólares y para proyectos académicos o de código abierto. Si no, la licencia Professional o Enterprise es de pago | API fluida en C#, sin dependencias nativas que instalar aparte (incluye SkiaSharp). Es la más simple para una constancia de una página con logotipo, código y huella. Hay que declarar la licencia en el arranque (`QuestPDF.Settings.License = LicenseType.Community`) |
| PDFsharp y MigraDoc (`PDFsharp-MigraDoc`) | 6.2.4 | 06/01/2026 | MIT | Gratis | Puramente .NET. Más trabajo manual de maquetación. **Atención**: la versión 6.5.0 (14/10/2026) aparece en NuGet con licencia `AGPL-3.0-only`. Por eso se propone la 6.2.4, que es MIT, y antes de instalarla se debe confirmar el cambio de licencia en el sitio del proyecto |
| iText Core (`itext`) | 9.8.0 | 30/09/2026 | AGPL-3.0 o licencia comercial | Gratis solo si todo el sistema se publica con AGPL. Si no, la licencia comercial es de pago con precio a cotizar | La más completa (PDF/A, firmas). La AGPL obliga a publicar el código del servicio, así que no conviene sin licencia comercial |

**Recomendación**: QuestPDF 2026.9.2 si el proyecto califica como académico o de bajos ingresos, que es el caso de la entrega del curso. Si la institución que lo adopte supera el umbral, PDFsharp-MigraDoc 6.2.4 (MIT) evita el costo a cambio de más código de maquetación. El PDF se genera en Infrastructure detrás de un puerto de Application (RNF-24), con el mismo contenido canónico que ya firma la huella de la constancia, y se descarga desde el endpoint `descargarConstanciaEnPdf` (`GET /constancias/{constanciaId}/pdf`, FR-291).

**Decisión (enmienda 11)**: QuestPDF 2026.9.2 con la QuestPDF Community License v3.0.

**Licencia y licenciataria**:

- La Community License v3.0 **excluye al sector público**, salvo las instituciones académicas. Una entidad pública que instale QuestPDF en sus propios servidores no puede ampararse en ella aunque no cobre por el servicio.
- La licenciataria es **la persona responsable del proyecto, como operadora del servicio en la nube** (Mesa de Partes Virtual como servicio para varias instituciones). Sus ingresos anuales son menores a USD 1 000 000, que es el umbral de la licencia comunitaria. Las instituciones que usan el servicio no instalan ni ejecutan QuestPDF: lo ejecuta la operadora en su infraestructura.
- La API declara la licencia al arrancar con `QuestPDF.Settings.License = LicenseType.Community`, en Infrastructure, junto al adaptador.
- **Revisión obligatoria**: si algún día el sistema se instala en servidores de una institución pública (o la operadora deja de cumplir el umbral de ingresos), se debe revisar la licencia antes de desplegar. Las salidas son comprar la licencia que corresponda o pasar a PDFsharp-MigraDoc 6.2.4 (MIT). Como el PDF se genera detrás de un puerto de Application, el cambio de librería toca solo el adaptador de Infrastructure y sus pruebas.
- La licencia y estas condiciones se anotan en `docs/licencias.md` al instalar el paquete (T387).

**Accesibilidad**: la constancia en HTML imprimible (R-206) sigue siendo la vista accesible principal (WCAG 2.1 AA). El PDF es una descarga adicional con el título del documento y el idioma `es-PE` en sus metadatos.

## R-225 Playwright y axe para T267 y las pruebas de extremo a extremo (aprobada, enmienda 11)

Versiones consultadas en el registro de npm el 03/12/2026, con al menos 7 días de publicadas. La persona responsable las aprobó tal como están el 03/12/2026 (enmienda 11) y las instala ella (T387).

| Paquete | Versión propuesta | Publicada | Licencia | Notas |
|---------|-------------------|-----------|----------|-------|
| `@playwright/test` | 1.65.1 | 13/11/2026 | Apache-2.0 | La 1.65.2 salió el 01/12/2026 y aún no cumple los 7 días. Requiere Node 20 o superior. Después de instalarlo se descargan los navegadores con `npx playwright install chromium` |
| `@axe-core/playwright` | 4.14.1 | 24/11/2026 | MPL-2.0 | Depende de `axe-core ~4.14.1` (publicada el 16/11/2026), que llega con él. Pide `playwright-core` 1.0.0 o superior, que trae `@playwright/test` |

Instalación sugerida en `web/` como dependencias de desarrollo y con versión exacta: `npm install --save-dev --save-exact @playwright/test@1.65.1 @axe-core/playwright@4.14.1`. Las pruebas van en `e2e/` (T267) y usan el simulador de pagos.

## R-226 El recálculo de plazos corre una sola vez y deja registro (enmienda 10)

**Decisión**: cada recálculo de FR-276 tiene una clave (`plazos.dias_habiles_r223` para la regla de R-223) y corre una sola vez por institución. Al terminar escribe una fila en `ejecuciones_unicas` en la misma transacción que los vencimientos nuevos y su auditoría `plazo.recalculado`. Al arrancar, la API solo comprueba si esa fila existe.

**Por qué no en cada arranque** (lo que hacía T361):

1. **Un arranque no es un despliegue.** La API se reinicia por caídas, por escalado y por mantenimiento de la plataforma, y puede haber varias instancias a la vez. FR-276 pide corregir los plazos *porque cambió la regla*, y eso pasa una vez por despliegue de esa regla, no cada vez que arranca un proceso.
2. **El plazo es un dato con efecto jurídico.** El vencimiento que ve el administrado y que usa el personal no debe moverse por algo tan ajeno como un reinicio. Si el recálculo corre siempre, cualquier diferencia futura entre lo guardado y lo que da la calculadora (un error corregido en otra parte o un dato de calendario editado a mano) movería vencimientos abiertos sin una decisión ni una enmienda que lo respalde. Los cambios de horario y de días inhábiles de la institución ya tienen su propia regla y su propio registro en la hoja de ruta (FR-257). La clave hace que cada recálculo masivo sea una decisión explícita y fechada.
3. **Concurrencia entre instancias.** Dos instancias que arrancan juntas recalcularían los mismos expedientes a la vez. Con el registro en la misma transacción, la clave primaria `(institucion_id, clave)` deja pasar a una sola: la otra choca, revierte todo y no deja auditoría duplicada. La columna `version` del expediente, que es token de concurrencia, ya impide que se pisen los vencimientos.
4. **Costo.** Recalcular recorre todos los expedientes abiertos de cada institución en cada arranque, un trabajo que crece con el uso y retrasa el sistema justo cuando acaba de levantar. Comprobar una fila por institución cuesta casi nada.
5. **Trazabilidad.** La fila dice cuándo corrió y cuántos expedientes cambió en cada institución. Con las líneas `plazo.recalculado` de la auditoría, eso responde quién movió un vencimiento y por qué.

**Por institución y no global**: cada institución se procesa en su propio contexto con RLS (principio II). Con un registro por institución, una falla en una no obliga a repetir las demás, y una institución creada después corre el recálculo la primera vez que arranca la API. Como no tiene expedientes, termina enseguida y solo deja su fila.

**Alternativas descartadas**: un trabajo de Hangfire `fire-and-forget`, porque Hangfire es opcional en los entornos (`ConnectionStrings:Hangfire`) y su historial caduca, así que no sirve de registro permanente. Una migración de EF Core con SQL, porque la regla de días hábiles y los feriados móviles viven en C# (`CalculadoraDePlazos`, `FeriadosNacionales`) y no conviene duplicarlos en SQL. Una marca en la auditoría, porque la auditoría es un registro de hechos con catálogo cerrado y no un mecanismo de control.

---

## R-227 Enmienda 24 (P156): despliegue de la API en Render por el bloqueo de la cuenta de Azure

**Motivo.** El 2026-12-13 la cuenta de Azure del proyecto está bloqueada por un problema de facturación y la entrega es el 15/12/2026. Sin Azure no hay Container Apps (T137 y T138), Key Vault (T046) ni réplica mínima (T317). La persona responsable decidió desplegar la API como contenedor Docker en Render, en el plan gratuito para la entrega y después en la instancia de pago más pequeña. La decisión no cambia la arquitectura. Cambia el lugar donde corre el contenedor y de dónde sale la clave maestra. Azure Monitor no estaba en uso: los registros salen por la salida estándar y Render los muestra, con la misma redacción de datos personales (R-20 del módulo 1).

**Topología.** `navegador → Worker de Cloudflare (*.mesadepartesvirtual.win) → https://<servicio>.onrender.com → Neon (PostgreSQL, conexión directa con TLS) y Upstash (Redis con TLS)`. R2 y el DNS siguen en Cloudflare. Neon y Upstash están en AWS US East 1 (R-23), así que el servicio de Render se crea en su región de Virginia (US East) para que el tráfico a la base recorra poca distancia.

**Contenedor (T455).** Un `Dockerfile` de dos etapas en `src/MesaPartes.Api/Dockerfile`, con el repositorio como contexto. La etapa de compilación usa la imagen del SDK 10.0 que corresponde a `global.json` y publica `MesaPartes.Api` en Release. La etapa final usa `mcr.microsoft.com/dotnet/aspnet:10.0` (Debian, con los certificados raíz que necesita `VerifyFull`) y corre con el usuario sin privilegios de la imagen. Ningún secreto se copia a la imagen: un `.dockerignore` deja fuera `bin`, `obj`, `.dev-datos`, `web`, las pruebas y los resultados. Render construye la imagen desde el repositorio de GitHub. No hace falta el flujo de GitHub Actions de T137.

**Puerto y salud (T451).** Render indica el puerto en la variable `PORT` (10000 por defecto) y pide escuchar en `0.0.0.0`. Si `PORT` existe, la API escucha en `http://0.0.0.0:{PORT}`; si no, conserva lo que fije el hospedaje (8080 en la imagen). Un valor que no sea un puerto válido detiene el arranque con un mensaje que nombra la variable. `/alive` pasa a responder en todos los entornos: solo evalúa la comprobación `self` (etiqueta `live`), no consulta la base ni Redis y no devuelve datos, y Render la usa como comprobación de salud. `/health` sigue solo en desarrollo. Las dos rutas ya estaban exentas del secreto de origen (T032). TLS lo termina Render y la cookie de sesión sigue con `Secure`, sin depender del esquema que ve la API.

**Clave maestra (T449).** `Cifrado:Proveedor` acepta un valor nuevo, `VariableDeEntorno`, que lee una clave de 256 bits en base64 de `Cifrado:ClaveMaestra` (en Render, la variable secreta `Cifrado__ClaveMaestra`) y envuelve con AES-256-GCM, igual que la envoltura local. Las claves de plataforma (índices ciegos y datos de plataforma) se derivan con HKDF de esa clave (P023). La falla cerrada no cambia: sin `Cifrado:Proveedor`, fuera de desarrollo se exige Key Vault; `Local` y `KeyVaultFalso` siguen rechazados fuera de desarrollo; y una clave que falta o no tiene 256 bits detiene el arranque sin mostrar su valor. Que el nombre sea distinto de `Cifrado:ClaveMaestraLocal` evita que una clave de desarrollo llegue a producción por error.

**TLS hacia PostgreSQL (T450).** Fuera de desarrollo, las cadenas `ConnectionStrings:Aplicacion`, `ConnectionStrings:Cifrado` y `ConnectionStrings:Hangfire` que apuntan a un servidor que no es local (`localhost`, `127.0.0.1` o `::1`) deben llevar `SSL Mode` igual a `Require`, `VerifyCA` o `VerifyFull`. Si no, la API no arranca y el mensaje nombra la configuración, nunca su valor. Se recomienda `VerifyFull`, que además valida el certificado y el nombre del servidor de Neon. Las pruebas con Testcontainers no cambian, porque su servidor es local. La conexión sigue siendo la **directa** (sin `-pooler`), por RLS y por los bloqueos de Hangfire (R-23).

**Roles y RLS en Neon.** Render no cambia nada de la base. Los cuatro roles de `roles.sql` (`mpv_migrador`, `mpv_app`, `mpv_hangfire` y `mpv_cifrado`) se crean con el rol propietario de Neon, que no es superusuario, y `roles.sql` ya contempla ese caso (T031). T040 comprobó en Neon que se autentican sin `SUPERUSER` ni `BYPASSRLS`, que la migración deja RLS forzado y que las variables de sesión funcionan con la conexión directa. Las tablas del módulo 2 usan el mismo mecanismo. Para la entrega se usa una base nueva, `mesapartes_entrega`, en el proyecto de Neon de T039, para no mezclar los datos que dejan las pruebas de la categoría `Cloud`. En Neon los roles son de la rama y valen para todas sus bases, así que no hay que crearlos de nuevo ni cambiar sus contraseñas. Los permisos y privilegios por defecto sí son de cada base, así que `roles.sql` se ejecuta otra vez con el propietario sobre la base nueva. La API nunca usa el rol propietario.

**Migraciones (T452).** La API no migra al arrancar, igual que antes (R-14). Render gratuito no tiene trabajos de un solo uso ni consola, así que las migraciones se aplican desde el equipo de la persona responsable con un modo de un solo uso de la API, `--migrar`. Ese modo lee `ConnectionStrings:Migrador`, exige que el usuario sea `mpv_migrador`, exige TLS si el servidor no es local, aplica las migraciones pendientes con EF Core y termina con 0 o 1, sin mostrar contraseñas. Se usa antes de desplegar una versión con migraciones nuevas: primero se migra y después se despliega. A diferencia de `--preparar-base-de-datos` (T142), no aplica `roles.sql` ni asigna contraseñas, porque en Neon eso ya lo hacen el propietario y `tools/neon/Asignar-ContrasenasDeRoles.ps1`.

**Hangfire cuando Render apaga el servicio.** No hace falta código nuevo. (1) Los trabajos y su estado viven en PostgreSQL, en el esquema `hangfire`. Publicar un trabajo solo escribe en la base, así que ninguna solicitud espera al servidor de trabajos. (2) Al apagar, Render envía `SIGTERM` y espera 30 segundos antes de `SIGKILL`. El host de .NET detiene el servidor de Hangfire, que cancela sus trabajos en curso y los devuelve a la cola. Si el proceso muere antes, `Hangfire.PostgreSql` vuelve a entregar el trabajo cuando vence su tiempo de invisibilidad. Los trabajos son idempotentes (R-13), así que repetirlos no duplica efectos. (3) Los trabajos recurrentes que debieron correr mientras el servicio estaba apagado corren una vez al volver, igual que con la escala a cero (R-23, P035). En el plan gratuito, el barrido de expedientes y los reintentos de envíos se retrasan hasta la siguiente solicitud. La instancia de pago no se apaga y cumple lo que T317 pedía. Mientras el servicio está apagado, Hangfire no consulta Neon y Neon puede suspender su cómputo, como buscaba P035.

**Worker como único origen (T453 y T454).** `BACKEND_URL` es `https://<servicio>.onrender.com`. Render enruta por el encabezado `Host`, así que el Worker no reenvía el `Host` del visitante: el de la solicitud saliente es el de `BACKEND_URL`. El subdominio de la institución viaja en `X-Forwarded-Host`, que el Worker fija y la API valida contra `Plataforma:DominioBase` (T032). No hace falta CORS: el navegador solo habla con su propio subdominio, y el Worker reenvía `/api/*` en el mismo origen (R-01, opción B). La API no habilita CORS y no debe hacerlo. Si alguien llama directo a `onrender.com`, no tiene el secreto de origen y recibe `403 origen_no_autorizado`. Render gratuito no permite limitar el ingreso a las IP de Cloudflare (R-01, condición 2), así que el secreto queda como única barrera, con comparación en tiempo constante.

**IP del visitante (T453 y T454).** R-01, condición 3, decía que el backend usa la IP de `CF-Connecting-IP` solo si el secreto es válido. Esa parte no estaba implementada: la limitación por IP y la auditoría usan `RemoteIpAddress`, que detrás de Render es la del proxy, así que todos los visitantes compartirían el mismo límite. Además, Cloudflare documenta que en una subsolicitud de un Worker a otra zona de Cloudflare `CF-Connecting-IP` llega con la IP del Worker (`2a06:98c0:3600::103`) y no con la del visitante. Decisión: el Worker envía la IP en un encabezado propio, `X-Visitor-IP`, y descarta el que mande el visitante. La API lo lee solo cuando el secreto de origen es válido y es una IP bien formada, y con él reemplaza `RemoteIpAddress` antes de la limitación y la auditoría.

**Ajustes del despliegue realizado (P160).** (1) *Convivencia con el laboratorio anterior.* El dominio raíz y `www.mesadepartesvirtual.win` alojan un laboratorio en Somee que debe seguir funcionando. El comodín `*` del DNS (`AAAA 100::`, con proxy) solo responde por los nombres que no tienen registro propio, y `www` tiene el suyo. La ruta `*.mesadepartesvirtual.win/*` no coincide con el dominio raíz, pero sí con `www` y `static`, así que esos dos tienen rutas más específicas sin Worker (*Worker: None*): Cloudflare aplica la ruta más específica, y sin ellas el Worker atendería el laboratorio y respondería en `static` en lugar de R2. Las dos ya son nombres reservados del subdominio (FR-002). (2) *TLS de los logotipos.* El dominio `static.mesadepartesvirtual.win` del bucket `mpv-logotipos` exige TLS 1.2 como mínimo, en línea con el resto de la plataforma. (3) *Sin direcciones de Cloudflare propias del Worker.* Un Worker desplegado tiene por defecto una dirección `mesa-partes-virtual.<cuenta>.workers.dev` y direcciones de vista previa por versión. Esas direcciones ejecutan el mismo código con `ORIGIN_SECRET`, así que reenvían `/api/*` al backend con el secreto válido sin pasar por el dominio de la plataforma ni por sus reglas de zona. La API rechazaría el anfitrión porque no es de `Plataforma:DominioBase`, pero es una entrada que no hace falta. Decisión (T462): `workers_dev = false` y `preview_urls = false` en `wrangler.toml`, de modo que el único acceso sea el dominio propio; el cambio se aplica al volver a desplegar el Worker.

**Configuración inicial en producción (enmienda 27, P161).** El comando `--configuracion-inicial` (T065 y R-19 del módulo 1), a diferencia de `--migrar`, arranca la aplicación completa en `Production` para usar el servicio de invitaciones, el cifrado y la bandeja de salida. Por eso exige la misma configuración que el servicio de Render. Como Render gratuito no tiene consola, se ejecuta una sola vez desde el equipo de la persona responsable con `tools/produccion/Configuracion-Inicial-Produccion.ps1 -ArchivoDeCredenciales <ruta>` (T464):
1. El archivo tiene una variable por línea, `NOMBRE=valor` (el nombre con `__` como en Render). Se ignoran las líneas vacías y las que empiezan con `#`. El valor es todo lo que sigue al primer `=`, sin comillas. Una línea sin `=`, un nombre inválido o un nombre repetido detienen el script, que nombra el número de línea y nunca el valor.
2. El archivo debe estar fuera del repositorio. Si su ruta completa está dentro de la carpeta del repositorio, el script no corre.
3. Debe incluir `Plataforma__SuperadministradoresIniciales` (formato en spec.md, enmienda 27) y las variables de la sección 1 de `docs/despliegue-render.md`. `Plataforma__SuperadministradoresIniciales` no se carga en Render.
4. El script fija `ASPNETCORE_ENVIRONMENT` y `DOTNET_ENVIRONMENT` en `Production` (así no se leen los User Secrets de desarrollo ni `launchSettings.json`), carga las variables solo en su proceso y ejecuta `dotnet run --project src/MesaPartes.Api --no-launch-profile -- --configuracion-inicial` desde la raíz del repositorio.
5. Solo muestra la línea de resultado de la API, con los correos tapados y cualquier valor del archivo reemplazado. Los registros de compilación y de EF Core no se muestran. Al terminar, bien o mal, borra del proceso las variables que cargó (o restaura el valor previo si ya existían) y devuelve el código de salida del comando.
6. La API crea las invitaciones en `invitaciones_plataforma` y encola sus correos en Hangfire, en la misma base. Los envía el servidor de trabajos del servicio de Render, así que el servicio debe estar despierto (por ejemplo, abriendo `/alive`). Los enlaces llevan a `https://admin.mesadepartesvirtual.win/invitacion#token=…`, porque `Plataforma:Esquema` es `https` por defecto y no hay puerto.
7. El comando falla sin crear nada si ya existe un superadministrador. Repetirlo antes de activar invalida las invitaciones anteriores.
Alternativas descartadas: un endpoint o una semilla (R-19 los descarta), cambiar el comando de arranque del servicio de Render (el servicio dejaría de responder mientras tanto y la comprobación de salud fallaría) y pegar las variables en la consola (quedan en el historial de PowerShell).

**Secretos.** Todos van en variables de entorno de Render marcadas como secretas, nunca en el repositorio ni en la imagen: las tres cadenas de Neon, la de Upstash, la clave maestra, la clave de huella de la auditoría, el secreto de origen del Worker y las credenciales de R2 de logotipos y de documentos. Las variables que no son secretas (entorno, proveedor de claves, dominio, modo de Mercado Pago) también van en el panel. `ConnectionStrings:Migrador` no se carga en Render: solo se usa en el equipo de la persona responsable para `--migrar`. La lista con los nombres exactos está en T456.

**Límites conocidos del plan gratuito.** El servicio se apaga tras 15 minutos sin solicitudes y la primera solicitud siguiente tarda en responder mientras arranca. Los recursos son reducidos. No hay disco persistente, y la API no lo necesita porque no guarda estado.

**Límite que esta enmienda no resuelve.** Los adaptadores reales de correo y SMS (Resend y Twilio, T099 a T102) siguen diferidos. Fuera de desarrollo no hay enviadores reales registrados, así que hay que fijar `Mensajeria:UsarAdaptadoresFalsos = true` para que los trabajos de envío no fallen. Con eso los mensajes no se entregan y el buzón de desarrollo (`/dev/mensajes`) no está disponible. Los flujos que piden un código por correo o SMS no se pueden completar en el entorno desplegado hasta que se hagan T099 a T102. **Resuelto por la enmienda 25 (P157, R-228)**: fuera de `Development` y `Testing` se usan Resend y Twilio, y `Mensajeria:UsarAdaptadoresFalsos = true` ya no se acepta.

**Volver a Azure.** El adaptador de Key Vault (T047) y su selección siguen en el código. Volver exige una tarea propia: (1) crear la KEK en Key Vault; (2) fijar como semilla de plataforma la clave maestra actual, envuelta con la KEK (`Cifrado:SemillaDePlataformaEnvuelta`), para que las claves derivadas y los índices ciegos no cambien; (3) reenvolver con la KEK cada fila de `claves_institucion`, porque el formato de la envoltura de Key Vault (RSA-OAEP) es distinto del de AES-GCM; (4) cambiar `Cifrado:Proveedor` a `KeyVault`; y (5) borrar la variable de Render.

**Alternativas descartadas.** Esperar a que se desbloquee Azure, porque no hay fecha y la entrega es el 15/12/2026. Usar `Local` en producción, porque mezcla la clave de desarrollo con la de producción y rompe la falla cerrada que prueba T047. Aplicar las migraciones al arrancar la API, porque la API se conectaría con un rol con permisos de DDL (R-14) y dos instancias podrían migrar a la vez durante un despliegue. Usar `CF-Connecting-IP` desde la API, porque Cloudflare lo sobrescribe en subsolicitudes entre zonas.

**Fuentes consultadas (2026-12-13).** [Render, Web Services](https://render.com/docs/web-services) (puerto `PORT`, 10000 por defecto, escuchar en `0.0.0.0`); [Render, Your First Deploy](https://render.com/docs/your-first-deploy) (apagado tras 15 minutos en el plan gratuito); [Render, Blueprint YAML Reference](https://render.com/docs/blueprint-spec) (`SIGTERM` y 30 segundos de espera por defecto); [Cloudflare, encabezados HTTP](https://developers.cloudflare.com/fundamentals/reference/http-headers/) (`CF-Connecting-IP` en subsolicitudes entre zonas).

---

## R-228 Enmienda 25 (P157): correo con Resend y SMS con Twilio en el entorno desplegado

**Motivo.** Con la API en Render (R-227) se usaban los adaptadores falsos, así que no llegaba ningún correo ni SMS. Los proveedores ya estaban elegidos desde P069 (R-08 del módulo 1): Resend para el correo y Twilio para el SMS. Esta enmienda fija cómo se llaman, dónde van sus credenciales y qué pasa cuando fallan. No cambia la bandeja de salida, los reintentos ni los estados de los avisos.

**Sin SDK ni paquetes nuevos (T099).** Las dos API se llaman por HTTP con `IHttpClientFactory` y el manejador estándar de resiliencia que ServiceDefaults agrega a todo cliente (`Microsoft.Extensions.Http.Resilience`, ya aprobado en T010 y referenciado por Infrastructure). No se instala el SDK de Twilio ni el de Resend.

**Correo (Resend).** `POST https://api.resend.com/emails` con `Authorization: Bearer <clave de API>` y un JSON con `from`, `to` (una lista con el destinatario), `subject` y `text`. Resend responde con el `id` del correo. El remitente sale de `Mensajeria:Correo:Remitente`, por ejemplo `Mesa de Partes Virtual <no-responder@mesadepartesvirtual.win>`, y su dominio debe ser el de `Plataforma:DominioBase` o la API no arranca. Resend rechaza con `403` un remitente de un dominio sin verificar. **Enmienda 26 (P158, R-229)**: el dominio verificado en Resend es `correo.mesadepartesvirtual.win`; el remitente es `Mesa de Partes Virtual <no-responder@correo.mesadepartesvirtual.win>` y la API acepta el dominio base o un subdominio suyo.

**SMS (Twilio).** `POST https://api.twilio.com/2010-04-01/Accounts/{CuentaSid}/Messages.json` con autenticación básica (el SID de una clave de API como usuario y su secreto como contraseña) y un formulario `application/x-www-form-urlencoded` con `To`, `MessagingServiceSid` y `Body`. Se usa un *Messaging Service* en lugar de un número `From`, para cambiar el remitente desde el panel sin tocar la configuración (T100 del módulo 1). La clave de API se puede revocar sin cambiar el *Auth Token* de la cuenta, que la API no usa. **Enmienda 26 (P158, R-229)**: la cuenta de prueba no permite crear *Messaging Services*; el adaptador acepta también un número remitente `From` en E.164 (`Mensajeria:Sms:Twilio:NumeroRemitente`), y debe estar configurado exactamente uno de los dos.

**Celular en E.164.** El dominio guarda el celular como 9 dígitos que empiezan con 9 (`ReglasDeRegistro.CelularValido`). El adaptador de Twilio lo envía como `+51` seguido de esos 9 dígitos y acepta también un valor que ya venga como `+519XXXXXXXX`. Cualquier otro valor es un fallo del envío, sin mostrar el número.

**Fallos.** Un adaptador real hace un solo intento por cada intento de la bandeja de salida. Una respuesta que no es de éxito, una excepción de red o un tiempo agotado (10 segundos) salen como `EnvioNoAceptadoException`, con el proveedor y el código de estado HTTP o el tipo de error, nunca el cuerpo de la respuesta, que puede repetir el destinatario. El trabajo de envío ya registra solo el tipo de la excepción y reintenta con su retroceso (R-08); al agotar los intentos, el aviso queda fallido (FR-249, FR-306). En el cliente HTTP, los reintentos del manejador estándar se desactivan para los métodos no idempotentes, como `POST`, igual que en el cliente de Mercado Pago (R-201): si el cliente también reintentara, un correo aceptado pero con la respuesta perdida podría llegar varias veces en un mismo intento. El cortacircuitos y el tiempo de espera se conservan. Esto precisa la línea de R-08 que decía «reintentos con *jitter*» en los clientes de los adaptadores.

**Registros.** Los dos clientes HTTP se registran sin los registros de solicitud de `IHttpClientFactory` (`RemoveAllLoggers`), porque la ruta de Twilio lleva el SID de la cuenta. Ni la clave, ni el destinatario, ni el texto se escriben en un registro (FR-035).

**Selección por entorno.** En `Development` y `Testing` se usan siempre los adaptadores falsos y el buzón `/dev/mensajes`. En cualquier otro entorno se usan Resend y Twilio. `Mensajeria:UsarAdaptadoresFalsos = true` fuera de esos dos entornos detiene el arranque. Si falta una configuración de Resend o de Twilio, o un identificador no tiene el prefijo que le corresponde (`AC` para la cuenta, `SK` para la clave de API, `MG` para el *Messaging Service*), la API no arranca y el mensaje nombra la configuración, nunca su valor.

**Configuración** (en Render, variables de entorno con `__` como separador; la lista está en `docs/despliegue-render.md`): `Mensajeria:Correo:Remitente`, `Mensajeria:Correo:Resend:ClaveDeApi` (secreta), `Mensajeria:Sms:Twilio:CuentaSid` (secreta), `Mensajeria:Sms:Twilio:ClaveDeApiSid` (secreta), `Mensajeria:Sms:Twilio:SecretoDeApi` (secreta) y `Mensajeria:Sms:Twilio:ServicioDeMensajeriaSid`. Además, `Mensajeria:AvisosPorSms = true` (FR-287), porque el SMS ya se entrega.

**Riesgos por verificar en el panel.** (1) La guía de la cuenta de prueba de Twilio dice que solo envía a números verificados (hasta 5), solo al país del registro, y que en la prueba no se permiten textos libres. Si el panel lo confirma, los códigos y avisos no llegan con la cuenta de prueba y hay que pasar a una cuenta de pago antes de la demostración. (2) El plan gratuito de Resend tiene un tope diario y mensual de envíos; un `429` es un fallo más y se reintenta. (3) Fuera de alcance: los avisos de entrega de Twilio y los rebotes de Resend. El estado del aviso refleja que el proveedor aceptó el mensaje, no que llegó al teléfono o al buzón.

**Alternativas descartadas.** El SDK de Twilio, porque una sola llamada no justifica un paquete nuevo con su propio cliente HTTP. Dejar los reintentos del manejador estándar en `POST`, por los duplicados. Enviar con el *Auth Token* de la cuenta, porque no se puede revocar sin afectar todo lo demás de la cuenta. Credenciales por institución, porque el remitente es la plataforma y ninguna institución tiene cuenta propia.

**Fuentes consultadas (2026-12-13).** [Resend, Send Email](https://resend.com/docs/api-reference/emails/send-email); [Resend, Errors](https://resend.com/docs/api-reference/errors); [Twilio, Message resource](https://www.twilio.com/docs/messaging/api/message-resource); [Twilio, Requests to Twilio](https://www.twilio.com/docs/usage/requests-to-twilio) (clave de API como usuario de la autenticación básica); [Twilio, cuenta de prueba](https://www.twilio.com/docs/usage/tutorials/how-to-use-your-free-trial-account).

---

## R-230 Enmienda 28 (P162): ajuste del logotipo en el navegador y errores por causa

**Hallazgo.** El `422` del logotipo en producción no venía del contenedor. `Logotipo.Validar` lee la firma y las dimensiones del encabezado con `ReadOnlySpan<byte>` y `BinaryPrimitives`, sin bibliotecas de imágenes ni nativas, y no hay ningún `catch` en la ruta. Se construyó la imagen de `src/MesaPartes.Api/Dockerfile` (Ubuntu 24.04, .NET 10.0.16), se ejecutó el Domain real dentro de ella y dio los mismos resultados que en Windows para los mismos PNG (300×300 y 1024×1024 válidos; 800×600 rechazado por proporción; 1200×1200 de 4 MB rechazado por tamaño). Lo que sí fallaba era la información: tres reglas distintas con un solo código (`logotipo_invalido`), un texto fijo en la interfaz y ningún registro del motivo.

**Decisión.** (1) El navegador ajusta la imagen antes de subirla. (2) El servidor conserva la validación como segunda barrera. (3) El rechazo informa su causa con códigos propios y se registra sin contenido.

**Ajuste en el navegador.** Se decodifica con `createImageBitmap` (con `HTMLImageElement` como alternativa si no existe), se dibuja en un `<canvas>` de 512 × 512 con fondo `#f3ebdd` y se exporta con `canvas.toBlob('image/png')`. El encaje es el de `contain`: factor = `min(512 / ancho, 512 / alto, 1)`, sin ampliar imágenes pequeñas (evita el desenfoque), centrado con posición entera; no se recorta ni se deforma. Una imagen vertical queda con bandas laterales de pergamino, una horizontal con bandas arriba y abajo, y una de más de 1024 px se reduce. Como el lienzo se dibuja de nuevo, el PNG resultante no conserva EXIF, ubicación ni perfiles ICC del original. Si el PNG pesa más de 1 MB (imágenes con mucho detalle), se exporta con `toBlob('image/webp', 0.92)`; si aun así pasa de 1 MB, se baja la calidad en pasos hasta que quepa o se informa el error. Un GIF animado o un formato que el navegador decodifica pero que el servidor no admite también termina como PNG, lo que es aceptable. La parte geométrica (`calcularEncaje`) es una función pura que se prueba sin lienzo; el dibujo y la exportación se prueban con un lienzo falso inyectado, porque jsdom no implementa `canvas`.

**Fondo pergamino.** Usa la constante `COLOR_DE_FONDO` de `contraste.ts`, que repite el token `--color-pergamino`; así las zonas que el ajuste agrega no se distinguen del fondo de la interfaz.

**Vista previa.** Se genera desde el Blob ya ajustado con `URL.createObjectURL` (permitido por `img-src blob:` de la política del Worker, P051) y se libera con `URL.revokeObjectURL` al cambiar de archivo o desmontar. Es exactamente lo que se sube.

**Códigos de error.** `logotipo_formato_invalido` (firma no reconocida, encabezado dañado o dimensión cero), `logotipo_dimensiones_invalidas` (más de 1024 px) y `logotipo_proporcion_invalida` (más de 5:4), todos `422`; `logotipo_demasiado_grande` sigue siendo `413`. Los mensajes del servidor y de la interfaz van en usted, con las cifras permitidas y sin dos puntos a mitad de frase. Las dimensiones y el tamaño viajan como extensiones del problema (`ErrorDeDominio.ConExtensiones`), que nunca contienen datos personales.

**Registro.** El controlador, al recibir un fallo de logotipo, escribe un aviso con `LoggerMessage` que contiene el código (la regla), `ancho`, `alto` y `tamano`; nunca el contenido, el nombre del archivo ni la persona. Los errores inesperados (por ejemplo, R2 caído) no son errores de dominio: se propagan como excepciones, `ManejoDeErroresMiddleware` los registra con el tipo y responde `500 error_interno`.

**Alternativas descartadas.** Recortar la imagen (pierde contenido del logotipo); ampliar las pequeñas (desenfoca); usar un paquete de procesamiento de imágenes en el servidor (la regla del proyecto exige consultar antes de instalar paquetes y la segunda barrera no lo necesita); relajar los límites del servidor (se pidió no debilitarlos).

## R-229 Enmienda 26 (P158): orden de Mercado Pago sin reintentos del cliente HTTP y remitentes reales de correo y SMS

**Hallazgo (pagos).** En T102 una prueba con el manejador estándar de resiliencia que ServiceDefaults agrega a todo cliente HTTP (`ConfigureHttpClientDefaults`) mostró que el `POST` se seguía reintentando aunque se configuraran las opciones `{cliente}-standard` con `DisableForUnsafeHttpMethods`. `InfraestructuraDePagos` (T271) registra el cliente de Mercado Pago con ese mismo patrón, así que la creación de la orden (`POST /v1/orders`) podía reintentarse en el cliente HTTP ante un `5xx`, un `429` o un tiempo agotado.

**Decisión (pagos).** Igual que en R-228: el cliente de Mercado Pago quita los manejadores de resiliencia heredados (`RemoveAllResilienceHandlers`) y agrega uno propio con el tiempo de espera de 8 segundos de R-201, sin reintentos para los métodos no idempotentes. Las consultas (`GET /v1/orders/{id}` y `GET /users/me`) se siguen reintentando. Primero se escribe una prueba con un servidor HTTP falso, sin red, que cuenta las solicitudes y se ve en rojo.

**Clave de idempotencia.** La referencia de `POST /v1/orders` marca `X-Idempotency-Key` como requerido, de 1 a 128 caracteres (sugiere un UUID); sin él responde `400 empty_required_header`, y con una clave ya usada responde `409 idempotency_key_already_used`. El cliente ya la envía desde T270 con el identificador interno del pago (`pago.Id`, un UUID), que es la orden del sistema: un reintento del mismo intento de pago nunca crea dos órdenes. La página no dice si con la misma clave y el mismo cuerpo devuelve la orden ya creada, así que el `409` se sigue tratando como «pasarela no disponible» y la persona inicia otro intento de pago, con otra clave. No cambia el código de la clave; se agrega una prueba que fija que es el identificador del pago y que el `POST` lleva una sola solicitud.

**Remitente del correo.** El dominio verificado en Resend es `correo.mesadepartesvirtual.win`, un subdominio de envío. El remitente pasa a ser `Mesa de Partes Virtual <no-responder@correo.mesadepartesvirtual.win>`. La validación de arranque acepta una dirección cuyo dominio sea `Plataforma:DominioBase` o termine en `.` seguido de él; un dominio que solo lo contiene (por ejemplo `mesadepartesvirtual.win.otro.com`) sigue deteniendo el arranque. No se agrega una variable para el subdominio: el remitente ya lo nombra y Resend rechaza con `403` un dominio sin verificar.

**Remitente del SMS.** La cuenta de prueba de Twilio no permite crear *Messaging Services* (exige *Upgrade*). La persona responsable comprobó el 2026-12-13 que un SMS de prueba desde el número de Twilio llega a un celular de Perú. El adaptador acepta `Mensajeria:Sms:Twilio:NumeroRemitente`, un número en E.164 (`+` y de 8 a 15 dígitos, sin empezar en 0), que viaja como `From` en lugar de `MessagingServiceSid`. Debe estar configurado exactamente uno de los dos: si faltan ambos o están los dos, la API no arranca fuera de `Development` y `Testing`, y el mensaje nombra las dos configuraciones sin mostrar sus valores. Al pasar a una cuenta de pago se puede volver al *Messaging Service* quitando el número.

**Alternativas descartadas.** Un reintento propio de la orden en el servicio de pagos, porque la persona ya puede iniciar otro intento y el `409` no devuelve la orden. Una variable aparte para el subdominio de envío, porque duplica lo que dice el remitente. Exigir el *Messaging Service* y pasar ya a una cuenta de pago, por costo y porque el número de prueba ya entrega a Perú.

**Fuentes consultadas (2026-12-13).** [Mercado Pago, Crear orden (Orders, pagos online)](https://www.mercadopago.com.pe/developers/es/reference/orders/online-payments/create/post); [Twilio, Message resource](https://www.twilio.com/docs/messaging/api/message-resource) (`From` o `MessagingServiceSid`).

## R-231 Enmienda 29 (P163): el rechazo de Twilio se registra con su código de error y el estado HTTP

**Hallazgo.** En producción el correo de activación llegaba y el SMS no. Los registros de Render solo mostraban líneas de Polly («Execution attempt. Source: 'Twilio-standard//Standard-Retry' … Result: '400', Handled: 'False', Attempt: '0'»), que dicen el estado pero no la causa, y Twilio no mostraba el mensaje en *Messaging Logs* (un `400` rechaza la solicitud antes de crear el mensaje). R-228 había dejado que el adaptador nombrara en la excepción solo el proveedor y el estado HTTP, y que el trabajo de envío registrara solo el tipo de la excepción; el cuerpo de la respuesta no se leía porque repite el celular. El resultado era que nada en los registros indicaba por qué Twilio rechazaba el envío. Twilio responde sus errores con un JSON `{"code":21608,"message":…,"more_info":…,"status":400}` y el `code` es un entero que identifica la causa (número no verificado en una cuenta de prueba, remitente que no corresponde, destino inválido y similares).

**Decisión.** Ante un rechazo, `EnviadorDeSmsTwilio` lee el cuerpo con un tope de 16 KB y toma **solo** el campo `code`, y solo si es un entero positivo de hasta 6 dígitos; cualquier otra cosa (texto que no es JSON, cuerpo cortado, `code` como cadena, decimal, negativo, nulo o enorme) da «sin código». Registra un aviso `Warning` con el estado HTTP y el código (`Twilio no aceptó el SMS (HTTP 400, código de error de Twilio 21608).`) o, sin código, con el estado. La excepción `EnvioNoAceptadoException` lleva el mismo dato en su mensaje y en dos propiedades (`EstadoHttp` y `CodigoDelProveedor`). No se registra ni se guarda el celular, el texto del mensaje, `message`, `more_info` ni el cuerpo. Resend no cambia. Con el código se busca la causa en la tabla de errores de Twilio (`https://www.twilio.com/docs/api/errors/{código}`), que no requiere cuenta de pago.

**Por qué aparece `Twilio-standard//Standard-Retry` si T102 quitó el manejador de ServiceDefaults.** Porque esa línea es del manejador propio del cliente. `ConResilienciaPropia` ejecuta `RemoveAllResilienceHandlers()` y luego `AddStandardResilienceHandler`, y `AddStandardResilienceHandler` nombra su canalización `{cliente}-standard`, igual que el de ServiceDefaults, así que el nombre no distingue uno del otro. Polly emite «Execution attempt» (con el resultado, `Handled` y el número de intento) cada vez que la estrategia de reintentos evalúa una respuesta, aunque no vaya a reintentar. `Handled: 'False'` y `Attempt: '0'` significan que evaluó el primer intento y no lo consideró reintentable: con `DisableForUnsafeHttpMethods()` ningún `POST` se reintenta. Una prueba lo fija para los estados 400, 408, 429, 500, 502 y 503: el servidor falso recibe una sola solicitud y el registro trae exactamente una línea `Standard-Retry`, con `Attempt: '0'` y `Handled: 'False'` (con dos manejadores apilados habría dos). Varias líneas en Render son varios intentos de la bandeja de salida (R-08), cada uno con su propio intento 0, no reenvíos del cliente HTTP. No hay cambio de decisión en este punto.

**Alternativas descartadas.** Registrar el cuerpo de la respuesta o el `message` de Twilio (repiten el celular, FR-035); desactivar los registros de Polly (son la única señal de que el manejador no reintenta); consultar el Debugger de Twilio (exige cuenta de pago).

**Fuentes consultadas (2026-12-13).** [Twilio, Error and warning dictionary](https://www.twilio.com/docs/api/errors); [Twilio, Message resource](https://www.twilio.com/docs/messaging/api/message-resource).

## R-232 Enmienda 30 (P164): canal SMS configurable, códigos solo por correo y celular de contacto opcional

**Hallazgo.** Con el registro de R-231, los rechazos de Twilio en Render traen el código 572006: la cuenta de prueba no admite SMS con texto propio. No se pagará Twilio por ahora. El SMS dejaba sin activar a cualquier persona invitada, porque la activación exigía el código del celular.

**Configuración.** `Mensajeria:CanalSms` (en Render, `Mensajeria__CanalSms`) vale `Encendido` o `Apagado`, sin distinguir mayúsculas. Ausente o vacío vale `Apagado`. Cualquier otro valor detiene el arranque en todos los entornos con un mensaje que nombra la configuración y los dos valores permitidos, nunca el valor leído (falla cerrada, como R-227). El valor se lee una vez al componer la aplicación y se entrega a Application como `OpcionesDeMensajeria` (`SmsEncendido`), un registro inmutable sin dependencias, para que los casos de uso no lean la configuración. `Mensajeria:AvisosPorSms` desaparece y `GET /institucion/actual` informa `avisosPorSms = SmsEncendido`.

**Adaptadores.** Fuera de `Development` y `Testing`, Resend se exige siempre. Twilio se exige y se registra solo con el canal encendido. Con el canal apagado no se leen sus variables y `IEnviadorDeSms` es `EnviadorDeSmsApagado`, que no llama a nadie y lanza `EnvioNoAceptadoException` («El canal SMS está apagado.»), sin destinatario ni texto. Así, un SMS que quedó pendiente antes de apagar el canal termina fallido con los reintentos de siempre (R-08) y no se envía. En `Development` y `Testing` siguen los adaptadores falsos y el canal decide si se encolan SMS.

**Casos de uso.** `ServicioDeGestion` encola el SMS de la observación y de la respuesta solo si `SmsEncendido` y el solicitante tiene un celular verificado; si no, la notificación queda con `MensajeSmsId` nulo y `avisoSms` se omite, como ya pasaba sin celular. La vista previa de la notificación (FR-305) omite `celularOculto` en los mismos casos, para no anunciar un SMS que no saldrá. `RepositorioDeGestion` entrega el celular solo si `celular_verificado` es verdadero.

**Registro y activación.** El registro del administrado y la activación de la invitación del personal emiten y verifican solo el código del canal `correo` (6 dígitos, 10 minutos, 5 intentos, 45 segundos entre envíos y 5 por hora, sin cambios, R-06). `POST /registro/{id}/reenviar` acepta solo `correo`. El celular de contacto del administrado se valida con la misma expresión de FR-008 (`^9[0-9]{8}$`) solo si viene con texto; vacío o solo espacios se guarda como nulo. La cuenta nace con `celular_verificado` falso. El personal y los superadministradores ya no envían `celular`: sus solicitudes rechazan con `422 validacion` cualquier propiedad que el esquema no admite (`JsonUnmappedMemberHandling.Disallow`), para que un cliente antiguo no crea que su celular se guardó. `VerificarRegistro` hace lo mismo con el antiguo `codigoCelular`.

**Base de datos.** La migración `CelularOpcional` cambia `usuarios.celular` a nulo con `ALTER COLUMN … DROP NOT NULL`: no borra ni reescribe filas. Los registros pendientes guardan sus datos en un JSON cifrado y no cambian de esquema. La tabla de códigos conserva el canal `sms` para la verificación futura.

**Reglas copiadas a mano.** La ayuda del subdominio de la web enumeraba los nombres reservados a mano y le faltaba `correo` (T463). La web tendrá un solo módulo con la lista (`nombresReservados.ts`) y el texto se arma de ella («No se puede usar www, api, … ni correo.»). Como la web no comparte código con .NET, una prueba de arquitectura lee ese archivo y exige que su lista sea igual a `Subdominio.NombresReservados`. La misma técnica se aplica a los otros textos de la web que repiten a mano una cifra o una lista de una regla del servidor y que se encuentren en la revisión (T476 los enumera en sus notas).

**Diseño futuro (no se implementa).** Al encender el canal de forma permanente: (1) el registro con celular de contacto agrega el código del celular (canal `sms`, propósito `registro`) en la misma pantalla que el del correo; (2) una cuenta con celular sin verificar lo verifica desde *Mi cuenta* con su contraseña y un código por SMS (propósito nuevo `verificacion_celular`); (3) agregar o cambiar el celular sigue el camino de FR-041; (4) solo un celular verificado recibe avisos por SMS; (5) el personal y los superadministradores no tienen celular; (6) se publican textos legales nuevos que mencionen las alertas por SMS.

**Alternativas descartadas.** Pagar Twilio ahora (decisión de costo de la persona responsable). Mantener el celular obligatorio y sin verificar (pide un dato que no se usa, contra la proporcionalidad de la Ley 29733). Enviar avisos por SMS a un celular sin verificar con el canal encendido (un número mal escrito avisaría a un tercero). Ignorar en silencio `celular` y `codigoCelular` en las solicitudes (un dato del cliente nunca se descarta sin error). Borrar el adaptador de Twilio (el canal debe poder encenderse sin código nuevo). Servir la lista de reservados desde la API solo para el texto (un endpoint más para un dato estático; la prueba de arquitectura basta).

## R-234 Enmienda 32 (P166): recorrido completo en producción, legajo, flujo por instancias, entregable firmado y diagnósticos

Esta sección no cambia código. Registra dos diagnósticos de solo lectura (404 del personal y cierre de sesión), la investigación de la librería de PDF y las decisiones de diseño de la enmienda.

### Diagnóstico 1 (T484): `404 no_encontrado` del personal en `GET /expedientes/{id}/adjuntos/{id}/contenido`

**Solo lectura.** No se cambia código, datos ni configuración, no se leen secretos ni contenido de documentos y no se imprimen datos personales. Se corre contra una copia local o contra el registro de producción ya redactado.

**Síntoma.** El responsable de Secretaría académica, con el expediente ya tomado, recibe 404 al abrir un adjunto del administrado. El documento de respuesta sí abre.

**Candidatas, en el orden en que se revisan.**

1. **Permiso por rol o por área.** `ServicioDeMisExpedientes.PersonalConAcceso` es `[MesaDePartes, Director]`, con el comentario «mientras llega la regla por bandeja (corte 4)». Un responsable de área no está en la lista, así que `puede` es falso, el adjunto no se busca y la respuesta es `DocumentoNoExiste` (404, a propósito para no revelar que existe). **Es la causa más probable y ya se vio en el código, pero no está confirmada con una reproducción.** El documento de respuesta abre porque lo sirve otra ruta de gestión.
2. **Aislamiento por institución (RLS).** Comprobar que la sesión del personal fija `app.institucion_actual` antes de la consulta de `AdjuntoAsync` y que la fila del adjunto tiene la misma `institucion_id`.
3. **Clave del almacenamiento.** Comprobar que `ClaveObjeto` del adjunto existe en el bucket con el prefijo esperado y que `LeerAsync(institucionId, adjuntoId, clave)` no devuelve nulo. Hay un camino distinto para los adjuntos de borrador y los de expediente.

**Procedimiento.** (1) Una prueba de integración de solo lectura que crea un expediente con un adjunto y lo pide con cada rol (administrado dueño, mesa de partes, responsable de área con el expediente tomado, director, administrador) y anota el estado y el código. (2) Si el responsable de área recibe 404 y mesa de partes 200, la causa es la 1. (3) Si el 404 persiste con un rol permitido, se revisa en el registro de producción, que ya trae estado, código y bucket desde T478, si hay `NoSuchKey` (causa 3). (4) Si la consulta no devuelve la fila con la sesión del personal, es RLS (causa 2). El resultado se anota aquí antes de T485.

**Resultado (T484, 2026-12-14, confirmada).** `DescargaDeAdjuntosDelPersonalTests` recorre los roles contra `DescargarAdjuntoAsync` con el mismo repositorio y el mismo almacén. Mesa de partes y director abren el documento del administrado, el responsable de área recibe `no_encontrado` y el administrador de la institución también (esto último es correcto, no es personal de gestión). **Causa 1 confirmada**: `PersonalConAcceso` deja fuera a `responsable_area`. Causas 2 y 3 descartadas para esta falla, porque los roles que sí están en la lista leen por el mismo camino de persistencia y almacenamiento (consulta con filtro de institución y `LeerAsync` con la clave del adjunto) y no fallan. No se reprodujo contra producción ni contra R2 y no se leyó ningún secreto ni contenido. El documento de respuesta abre en producción por la vista de mesa de partes o del director, no por la de Secretaría académica.

**Decisión de diseño, independiente de la causa.** El personal lee los documentos del legajo con una ruta propia de gestión (`GET /gestion/expedientes/{id}/documentos/{documentoId}/contenido`) cuyos permisos son los del legajo (FR-308, FR-310). La ruta del administrado queda solo para el solicitante. Así no hay que abrir la regla de la ruta del administrado al personal.

### Diagnóstico 2 (T509, diferible): cierre de sesión tras una ausencia corta

**Solo lectura.** Candidata A, el tiempo de inactividad de la cookie (`ExpireTimeSpan`, `SlidingExpiration`) configurado muy corto, comprobable leyendo la configuración y el registro de la fecha de caducidad de la cookie emitida. Candidata B, las claves de Data Protection guardadas en memoria. Render gratuito duerme el servicio tras unos 15 minutos sin tráfico, al despertar genera claves nuevas y la cookie anterior ya no se puede descifrar, así que la persona vuelve a la pantalla de ingreso. Se distingue porque en B el registro muestra «The key … was not found in the key ring» y la cookie aún no había caducado. **Diseño propuesto.** Administrado 60 minutos de inactividad y personal 30. Aviso 2 minutos antes con «Seguir conectado» (renueva con una llamada autenticada). Regreso a la pantalla anterior tras ingresar con una ruta relativa interna validada. Si la causa es B, las claves se guardan en PostgreSQL con `PersistKeysToDbContext` (paquete MIT que requiere aprobación de la persona responsable) y protegidas con la clave maestra existente.

### Investigación 3 (T494): biblioteca para el PDF entregable firmado

**Necesidad.** Tomar un PDF de cualquier origen (subido por Dirección) y devolver el mismo PDF con una página de firma al final, sin tocar el original. Es **unir páginas existentes**, que QuestPDF (ya aprobado en R-224) **no hace**, porque solo crea documentos nuevos. Licencia permitida y costo cero.

| Opción | Licencia | Costo | Une un PDF existente | Observaciones |
|---|---|---|---|---|
| PDFsharp 6.2.4 (`PDFsharp`) | MIT | Cero | Sí (`PdfReader.Open` en modo importación y `AddPage`) | Puramente .NET. **La 6.5.0 figura con AGPL-3.0**, por eso se fija la 6.2.4 (R-224) y se confirma la licencia al instalar. No lee PDF cifrados ni con ciertas estructuras |
| PdfPig (`UglyToad.PdfPig`) | Apache-2.0 | Cero | Parcial (`PdfDocumentBuilder.AddPage` copia páginas, con limitaciones) | Pensada para leer y extraer. Menos madura para copiar páginas con recursos |
| iText Core | AGPL-3.0 o comercial | Cero solo con AGPL | Sí | Descartada por la AGPL (R-224) |
| QuestPDF solo | Comunitaria | Cero | No | Sirve para dibujar la hoja de firma, no para unir |

**Recomendación.** PDFsharp 6.2.4 para unir, más QuestPDF (ya aprobado, R-224) para dibujar la hoja de firma como un PDF de una página con sus fuentes incluidas. Así no hace falta una resolución de fuentes en Linux con PDFsharp. Ambas van detrás de un puerto de Application (`IGeneradorDeEntregable`) y el adaptador en Infrastructure. **El paquete nuevo lo aprueba la persona responsable y lo instala ella** (T494, [MANUAL]). Su licencia se anota en `docs/licencias.md`.

**Casos límite.** (1) Al subir el documento resultado se comprueba que PDFsharp puede abrirlo. Si no, `422 pdf_no_procesable` con un mensaje en usted, y no se guarda. (2) El original se guarda intacto con su SHA-256 y NO se reescribe. (3) El entregable es otro objeto cifrado con huella propia (`entregable_sha256`). (4) Se genera al notificar, después de recalcular la huella del original (FR-304). Si falla, `503` y no se deposita nada. (5) El código de verificación es el de la constancia de notificación (FR-244) y la leyenda dice «Firma electrónica simple. No es una firma digital con certificado acreditado». (6) Metadatos con título e idioma `es-PE`.

### Decisiones de diseño

- **Tipos de documento.** Se reutiliza `adjuntos.rol` con un valor nuevo `interno` (la restricción `ck_adjuntos_rol` se amplía con una migración). `requisito` y `subsanacion` son del administrado y `respuesta` es el documento resultado. No hay tabla nueva.
- **Legajo.** Es una proyección de lectura de `ExpedienteDeGestion`, sin tabla. La autorización por «en su poder, ya pasó por él o paso pendiente» se calcula con los movimientos y la ruta del expediente.
- **Acción de la ruta.** `atender` se renombra `revisar_visto_bueno` (migración del dato y del enum del contrato). El visto bueno es un movimiento de la hoja de ruta con nombre, cargo, fecha y hora y sin valor de firma, en la misma transacción que la derivación.
- **Después de la firma.** El expediente se mueve al área de mesa de partes con estado `resuelto` para notificar, lo que reemplaza que se quede en el área que preparó la respuesta (FR-302). Notifican solo mesa de partes (FR-303 se reduce).
- **Origen de los movimientos.** Inmutables (FR-230). Se corrige al escribir y, al leer los antiguos con origen igual al destino, se toma el destino del movimiento anterior.
- **Seguimiento.** Consulta de solo lectura por movimientos donde el área o la persona figura y estado distinto de notificado y archivado, con índice por `(institucion_id, area_id)` de movimientos. Siempre con el filtro de institución.
- **Pago.** `POST /expedientes/{id}/pagos/reconsultar` consulta a Mercado Pago de servidor a servidor con la credencial de la institución y aplica el resultado por el procesamiento idempotente del webhook (mismo `PagoProcesado`). Limitado a una vez cada 5 segundos. Si Mercado Pago no responde, `503 pago_no_disponible` y no cambia nada.
- **Botones.** Un solo componente compartido en la web con tres variantes. Ver plan.md.
- **Alternativas descartadas.** Un tipo de documento en una tabla aparte (duplica el cifrado y la lectura). Mantener la devolución de lo firmado (contradice una sola firma por expediente). Notificar desde el área que prepara la respuesta (mezcla la firma con la notificación).

**Alcance diferido.** El chatbot no se diseña. La razón es que no figura en la rúbrica del curso y no hay tiempo.

## R-233 Enmienda 31 (P165): fallos del almacenamiento de documentos, textos legales v1, fechas, contrato estricto y correos sin dos puntos

**Hallazgo (adjuntos).** `POST /presentaciones/borradores/{id}/adjuntos` respondió `500 error_interno` en producción por una `AmazonS3Exception`. El manejo de errores registra solo el tipo de la excepción (T066), así que no había causa. El adaptador de R2 de los documentos no capturaba nada.

**Decisión.** El adaptador captura `AmazonS3Exception` en guardar, leer (salvo `404`, que sigue siendo «no existe») y eliminar, registra solo `StatusCode`, `ErrorCode` y el bucket, y lanza `AlmacenamientoNoDisponibleException`. La API la responde `503 almacenamiento_no_disponible` con un mensaje en usted y sin dos puntos. Nunca se registra la clave del objeto, las claves de acceso, una URL firmada, el mensaje del servicio ni el cuerpo.

**Revisión de los encabezados que envía el SDK a R2 (hecha el 2026-12-14, sin cambiar el comportamiento).** Se capturó la solicitud real de `PutObject` del adaptador de documentos con el cliente de `CrearClienteS3`. No envía cifrado del lado del servidor, ACL, etiquetas ni suma de comprobación (`RequestChecksumCalculation = WHEN_REQUIRED` lo evita). Sí envía `X-Amz-Content-SHA256: STREAMING-AWS4-HMAC-SHA256-PAYLOAD`, `Content-Encoding: aws-chunked`, `X-Amz-Decoded-Content-Length` y `Expect: 100-continue`, es decir, firma por bloques del contenido. El adaptador de logotipos, en cambio, fija `DisablePayloadSigning = true`, lo que evita ese encuadre. Es el sospechoso principal, pero no está confirmado contra R2: la causa solo se sabe con el `ErrorCode` que ahora queda en el registro. Si coincide, el cambio es una línea (`DisablePayloadSigning = true` en `GuardarAsync`), que se hizo en T483 con su prueba.

**Textos legales v1.** La enmienda 30 dejó la versión 1 intacta («una versión publicada no se modifica»). La persona responsable decide el 2026-12-14 corregirla en su lugar porque es provisional y se debe quitar el celular como medio de verificación o aviso. Una migración (que corre con `--migrar`, con el dueño de la tabla, ya que la aplicación no puede escribir `textos_legales`) actualiza `contenido` y `contenido_hash` de los tres textos por identificador. Las aceptaciones guardan la referencia al texto, no su contenido, así que siguen válidas.

**Fechas.** Existe un formateador en la web (`formatoDeFechas.ts`, T373). En el servidor había dos copias con 24 horas (`dd/MM/yyyy H:mm`) en los avisos de la casilla y en el recálculo de plazos. Se unifican en `FormatoDeFechas` de Application. El resumen del horario de la web escribía «14:00 a 17:00» y pasa a «2:00 p. m. a 5:00 p. m.».

**Contrato estricto.** Se aplica `JsonUnmappedMemberHandling.Disallow` a los tres cuerpos del primer administrador, igual que en R-232 para la activación y la verificación.

**Dos puntos.** La prueba de arquitectura (T372) dejaba pasar los dos puntos antes de una dirección y un texto armado con dos cadenas (el primero terminaba en «:» y parecía un rótulo). Se quita esa excepción y se agrega una prueba sobre el texto renderizado de cada plantilla.

**Alternativas descartadas.** Publicar los textos legales como versión 2 (la 2 es de los definitivos de T096 y los usuarios ya aceptaron la 1 en pruebas). Cambiar a ciegas el firmado del contenido en R2 (no se confirmó la causa). Quitar «a las» de la web (está en la spec y en más de veinte pruebas, RNF-29 b).

## R-235 Enmienda 33 (P167): sello de firma sobre el PDF entregable, primera derivación y documento interno

Esta sección no agrega paquetes ni migraciones y no cambia el contrato. Precisa R-234 en lo del entregable.

### Sello de firma (T516)

**Decisión.** El adaptador `GeneradorDeEntregable` ya no agrega una hoja de firma al final. Dibuja el sello con QuestPDF como un PDF de una página con el tamaño de la última página del original, y PDFsharp lo estampa sobre esa página como una plantilla (`XPdfForm`) en el margen inferior. QuestPDF y PDFsharp ya están aprobados (T494), así que no hay paquetes nuevos. El estampado necesita las fuentes del sello incluidas en el PDF del sello, que QuestPDF ya incrusta.

**Medida del espacio libre.** El sello mide siempre lo mismo (alto fijo en puntos y ancho de la página menos los márgenes). Para saber si cabe, el adaptador interpreta el contenido de la última página con el lector de contenido de PDFsharp, recorre sus operadores de dibujo y toma el borde inferior más bajo de lo que se dibuja (texto, imágenes y trazos). Si ese borde deja libre el alto del sello más un margen de seguridad, el sello se estampa en el margen inferior. Si no se puede medir con certeza, por ejemplo porque la página tiene un fondo que cubre todo el papel, se trata como que no cabe. Una página final con solo el sello es mejor que tapar contenido.

**Página final.** Si no cabe, se agrega una página con el mismo tamaño que la última, con el nombre de la institución como encabezado y el mismo sello debajo. Por eso el puerto `IGeneradorDeEntregable` recibe el nombre de la institución y `IRepositorioDeGestion` lo lee con el filtro de la institución activa (principio II).

**Textos.** Se arman con una sola función para que ninguno termine en punto ni lleve «..»: la fecha y hora salen de `EtiquetaDeFirmaVista.FechaYHora`, que ya escribe «a. m.» y «p. m.» sin punto final. La huella de 64 caracteres se parte en dos líneas de 32. La leyenda es la de FR-326, sin punto final. La línea de la fecha termina en el resultado («02/09/2026 10:00 a. m. · Aprobado»), así que ninguna línea termina en punto aunque «a. m.» lleve el suyo.

**Letra monoespaciada.** QuestPDF solo trae Lato y no usa las fuentes del equipo (una familia como «Consolas» o «Courier New» lanza `DocumentDrawingException`, también en Windows), y la imagen de Render no tiene fuentes. Agregar un archivo de fuente o instalar fuentes en la imagen requeriría aprobación. Por eso el código de verificación y la huella se dibujan con un carácter por celda de ancho fijo, que se ve monoespaciado en cualquier servidor. Cada celda es más ancha que la letra más ancha posible (la «M» y la «W» en negrita del alfabeto de Crockford y los dígitos hexadecimales), porque un carácter que excede su celda hace fallar el diseño. Esa falla se vio en integración con códigos aleatorios y quedó cubierta con una prueba.

**Alternativas descartadas.** Estampar siempre sin medir (puede tapar contenido). Convertir la última página a imagen para medirla (pesado y pierde el texto del original). Mantener la hoja de firma además del sello (duplica la información y la persona responsable pidió quitarla).

### Primera derivación (T517)

**Diagnóstico (solo lectura, confirmado por la lectura del dominio).** `Expediente.Presentar` deja `AreaActualId` en el área del primer paso y `PasoRutaActual = 1`. `VerificarYDerivar` calcula el destino sugerido como el paso `PasoRutaActual + 1`. Con una ruta cuyo primer paso no es el de mesa de partes (Secretaría, Dirección, mesa de partes), el sugerido era Dirección. Derivar a Secretaría, el primer paso, se marcaba como desvío y el origen del movimiento era `AreaActualId`, es decir Secretaría. La hoja de ruta mostraba «De Secretaría académica a Secretaría académica». La web calcula lo mismo con el primer paso «pendiente» de la ruta, que tampoco es el primero. La ruta de demostración empieza en mesa de partes con «Revisar requisitos» y no se ve afectada.

**Decisión.** Si el paso en curso del expediente (el `PasoRutaActual`) no tiene la acción «Revisar requisitos», el primer paso aún no lo trabajó mesa de partes: el destino sugerido de la primera derivación es ese mismo paso y el origen del movimiento es el área de quien deriva, mesa de partes. El `PasoRutaActual` no avanza, porque ese paso queda en curso. Si tiene la acción «Revisar requisitos», todo sigue igual (el sugerido es el paso siguiente). La web propone por defecto el mismo destino con la misma regla. Los movimientos ya guardados no se tocan (FR-230).

**Alternativa descartada.** Mover el área inicial del expediente a mesa de partes al presentar. Cambia las bandejas, el acceso al legajo y los datos ya guardados, y necesitaría una migración.

### Documento interno que aparece como resultado (T518)

**Diagnóstico (solo lectura).** No hay una ruta de código que convierta un documento interno en resultado. El rol del adjunto se fija al crearlo (`Adjunto.DeInterno` guarda `interno` y `Adjunto.DeRespuesta` guarda `respuesta`), cada rol entra por su propia ruta (`POST .../documentos-internos` y `POST .../respuesta`), el legajo agrupa por rol y el documento resultado sale solo de `respuesta`. La web llama a una u otra subida según la zona. Lo que sí confunde es que, en el paso «Aprobar y firmar», Dirección ve dos zonas de subida con el mismo botón «Seleccionar archivo» (una en el legajo para documentos internos y otra llamada «Adjuntar la respuesta (PDF)» para el documento resultado), sin decir cuál se entrega. Un archivo elegido en la zona de la respuesta aparece como «Documento resultado», y si además se sube el mismo archivo en la otra zona queda en las dos listas. No se reprodujo una promoción automática, así que la prueba de servidor queda como guarda de la regla.

**Decisión.** Mantener la regla en el servidor con una prueba de guarda, y dejar clara la pantalla: la zona del documento resultado se llama «Documento resultado» y dice que es el único que recibe el administrado, la zona de internos dice que no se entregan, y el legajo repite esa distinción en los títulos de cada grupo. Los textos van en usted y sin dos puntos en medio de las frases.

## R-236 Enmienda 34 (P168): pruebas de extremo a extremo y de carga

Esta sección no agrega paquetes ni migraciones y no cambia el contrato ni el código de producción. Responde a los criterios 6 (pruebas de extremo a extremo) y 13 (pruebas de carga) de la rúbrica.

### Inicio de sesión y qué se automatiza sin secretos

El inicio de sesión del personal pide DNI, contraseña y un código TOTP de la aplicación autenticadora. El código TOTP se calcula en la prueba con la clave base32 de la cuenta de prueba (`apoyo.ts`, verificado con los vectores del RFC 6238 en T285), así que no hace falta ningún acceso especial. El registro del administrado y la recuperación de contraseña envían un **código de un solo uso por correo** que la prueba no puede leer sin abrir un buzón real, y por eso son manuales. Las claves, los DNI y las claves TOTP llegan por variables de entorno, que `playwright.config.ts` carga de `web/.env.e2e` (ignorado por git, con `process.loadEnvFile` de Node) y nunca se imprimen. Decisión: **no se agrega ninguna puerta trasera** (cuenta fija, código mágico o modo de prueba) a producción, porque abriría una vía de acceso que el sistema no debe tener.

### Escenarios de extremo a extremo

Carácter: **C** crítico, **N** normal y **M** manual. «Existente» quiere decir que ya lo cubre `hoja-de-ruta.spec.ts` (T285) y solo se numera.

| Id | Carácter | Escenario | Cuentas | Archivo |
|----|----------|-----------|---------|---------|
| E2E-01 | C | Consulta pública del TUPA sin sesión: catálogo con costo y plazo, y detalle con requisitos | ninguna | `acceso.spec.ts` |
| E2E-02 | C | Inicio de sesión del personal con segundo factor y bandeja de mesa de partes | MESA | `acceso.spec.ts` |
| E2E-03 | C | Presentar un trámite como ciudadano con PDF, por las pantallas, hasta el número de expediente | ADMINISTRADO | `presentar-tramite.spec.ts` |
| E2E-04 | C | Derivación de mesa de partes a Secretaría, que el responsable toma (existente) | ADMINISTRADO, MESA, RESPONSABLE | `hoja-de-ruta.spec.ts` |
| E2E-05 | C | Documento resultado, aprobación y firma de Dirección, notificación de Secretaría y apertura en la casilla con su constancia | ADMINISTRADO, MESA, RESPONSABLE, DIRECCION | `notificar-casilla.spec.ts` |
| E2E-06 | N | Observación y subsanación con el documento corregido (existente) | ADMINISTRADO, MESA | `hoja-de-ruta.spec.ts` |
| E2E-07 | N | Derivar a otra área exige el motivo y queda como desvío (existente) | ADMINISTRADO, MESA | `hoja-de-ruta.spec.ts` |
| E2E-08 | N | El personal no gestiona un expediente propio (existente) | PROPIO | `hoja-de-ruta.spec.ts` |
| E2E-09 | N | Una contraseña incorrecta no inicia sesión y no revela qué dato falló | ninguna | `acceso.spec.ts` |
| E2E-10 | N | Una ruta protegida sin sesión lleva a ingresar | ninguna | `acceso.spec.ts` |
| E2E-11 | N | Accesibilidad (axe, WCAG 2.1 A y AA) de portada, catálogo e ingreso | ninguna | `acceso.spec.ts` |
| E2E-12 | N | Un archivo que no es un PDF verdadero (`.exe` renombrado) no se acepta como documento | ADMINISTRADO | `presentar-tramite.spec.ts` |
| E2E-13 | N | La casilla del administrado abre con su lista y sin infracciones de axe | ADMINISTRADO | `acceso.spec.ts` |
| E2E-14 | M | Registro del administrado con el código de un solo uso del correo | ninguna | manual |
| E2E-15 | M | Recuperación de contraseña con el código de un solo uso del correo | ninguna | manual |
| E2E-16 | M | Pago con Mercado Pago en el entorno de pruebas del proveedor (el simulador tiene su propia prueba, T267) | ADMINISTRADO | manual |

Hay 13 escenarios automatizados y 3 manuales. Los manuales se documentan en `docs/pruebas-e2e.md` con sus pasos y su resultado esperado, y no entran en el porcentaje.

### Criterio de aprobación

Se aprueba la corrida cuando se cumplen las dos condiciones. Pasa al menos el 90 % de los escenarios automatizados (con 13, al menos 12) y pasan los cinco críticos (E2E-01 a E2E-05). Un escenario omitido por falta de variables **no cuenta como aprobado**, así que una corrida sin cuentas no aprueba. Las únicas omisiones aceptables son las que declara el propio escenario por una condición de los datos (por ejemplo, que la institución no tenga otra área a la que desviar en E2E-07) y se anotan en el informe. `e2e/evaluar-criterio.mjs` lee el informe JSON y aplica la regla.

### Ver fallar primero

En extremo a extremo la prueba es el entregable. No hay código de producción nuevo que esperar en rojo. Las pruebas se escribieron sin el stack levantado, así que lo único que se pudo comprobar antes es que compilan (`tsc`) y que Playwright las lista. **No se vieron fallar ni pasar** hasta que la persona responsable las corra contra Aspire; se declara en `tasks.md`.

### Umbrales de k6 por escenario

Todos los escenarios de lectura pública comparten el mismo umbral, que viene de la enmienda: p95 menor que 800 ms, p99 menor que 1500 ms, tasa de error menor que 1 % y checks sobre 99 %. La escritura y el punto de quiebre tienen umbrales propios, más holgados, porque cada escritura toca la base de datos, el almacenamiento cifrado y el contador de expedientes.

| Escenario | Prueba | Umbral |
|-----------|--------|--------|
| `lectura_publica` (portada, `/api/institucion/actual`, `/api/tramites` y detalle de un trámite) | humo, estrés local y demostración | p95 < 800 ms, p99 < 1500 ms, errores < 1 %, checks > 99 % |
| `escritura_presentacion` (crear borrador, adjuntar PDF y enviar) | solo estrés local | p95 < 2500 ms, p99 < 5000 ms, errores < 2 %, checks > 98 % |
| `calentamiento` (`/alive`) | demostración | solo registra el tiempo; Render gratuito se duerme y el primer acceso es lento |

Un umbral que se cruza en un escalón de la prueba de estrés no es un fallo de la prueba, es su resultado. Por eso el estrés usa `abortOnFail: false` y el informe marca el **punto de quiebre** como el primer escalón en que una métrica deja de cumplir (R-236, `docs/pruebas-de-carga.md`). Aun así el script termina con código distinto de cero si algún umbral no se cumple, como pide FR-332.

### Decisiones de la carga

- **Entrada local**. Los scripts llaman al Worker de desarrollo (`http://127.0.0.1:8787`) con el encabezado `Host` de la institución, no a la API, porque la API exige el secreto de origen que solo tiene el Worker (`ResolucionDeInstitucionMiddleware`). Así se mide el mismo camino que en producción, menos el borde de Cloudflare. Se puede apuntar a otra dirección con variables.
- **Una sesión para las escrituras**. El inicio de sesión tiene un límite de 10 por minuto por IP e institución (`LimitesOptions.InicioDeSesionPorMinuto`), y k6 sale de una sola IP. Cada usuario virtual no puede iniciar sesión por su cuenta sin recibir 429. Se inicia una vez en `setup()` y la cookie `__Host-mpv_sesion` se reenvía como encabezado (el contenedor de cookies de k6 no manda por http una cookie `Secure`). Es la sesión de una cuenta de prueba del administrado, de variables de entorno.
- **Memoria de una laptop de 16 GB**. Aspire ya consume una parte con PostgreSQL, la API, el Worker y Vite. El estrés llega a 60 usuarios virtuales como máximo (cada uno ocupa unos pocos MB en k6) y los PDF de escritura son de pocos KB. Los escalones y su duración se ajustan con variables.
- **Render**. El servicio gratuito es de un solo núcleo compartido y se duerme sin tráfico, así que la prueba de la demostración usa 5 usuarios virtuales como máximo, 60 segundos y solo lectura, sin credenciales. Calienta con `/alive` (que responde sin el secreto) hasta recibir `Healthy`. Si la solicitud pasa por el Worker de Cloudflare y este responde 403, 429 o una página de desafío, se registra y no se intenta evadir.
- **Resultados**. `handleSummary` devuelve un JSON y un HTML sencillo con estilos en línea y sin scripts ni recursos externos, con las métricas, los umbrales y el punto de quiebre. El generador es una función pura (`lib/resumen.js`) con pruebas de `node --test`.

## R-237 Enmienda 35 (P170): «Mi cuenta» del superadministrador, navegación de regreso y carga sin fin

Esta sección no agrega paquetes ni migraciones y no cambia el contrato. Precisa R-236 solo en lo de las pruebas de `web/e2e` y FR-324 en lo de «Mi cuenta».

### Diagnóstico de solo lectura de T520

**Síntoma.** En `admin.mesadepartesvirtual.win/plataforma/cuenta`, «No pudimos cargar su cuenta. Inténtelo de nuevo.» y, al reintentar, «Cargando su cuenta…» sin terminar.

**Recorrido.** La guardia (`GuardiaDeLaCuentaDeLaPlataforma`) llama a `GET /api/cuenta`, igual que `PantallaDeMiCuenta`. El Worker le agrega el anfitrión `admin` y el secreto de origen. El middleware de resolución fija el ámbito de **plataforma**, que no tiene institución. `CuentaController.Obtener` llama a `ServicioDeCuenta.ObtenerAsync`, que busca al usuario por identificador (el filtro de usuarios admite el ámbito de plataforma, porque sus filas tienen `institucion_id` nulo) y después, para todos los roles, consulta `Casilla` con `AnyAsync`.

**Causa.** `Casilla` es una entidad de institución (`IPerteneceAInstitucion`) y su filtro global lee `InstitucionActual`, que en el ámbito de plataforma **lanza `InvalidOperationException`** a propósito (falla cerrado, T065). La consulta nunca debió ejecutarse sin institución, así que la API responde 500 y la web muestra el aviso. La rama del área ya estaba protegida (`Roles.EsDePersonal`), pero la de la casilla no. Con una institución todo funciona, y por eso T512 y las pruebas de `GET /cuenta` pasaron, porque usan un subdominio de institución o una API simulada.

**Descartado.** El rol de la base de datos y las reglas RLS no intervienen: la excepción ocurre al armar la consulta, antes de llegar a PostgreSQL. La política RLS de usuarios ya admite `institucion_id` nulo en el ámbito de plataforma. El servidor no estaba dormido (`/alive` responde).

**Por qué el reintento se queda cargando.** Con un 500, la consulta reintenta con espera creciente (`debeReintentar`), y al pulsar «Reintentar» React Query vuelve a estado pendiente durante todos los reintentos, sin límite visible. Se trata en T522.

**Decisión.** Primero una prueba de integración con el servidor real y el host `admin` (superadministrador con segundo factor, `GET /cuenta` devuelve 200 con su rol, sin área ni casilla), vista en rojo. Después, `ObtenerAsync` consulta la casilla solo si el contexto no es de plataforma.

### Navegación de regreso (T521)

Cada pantalla secundaria lleva un enlace de regreso a su pantalla principal, con el texto «Volver al panel» en la plataforma y en el administrador de la institución, y «Volver a la bandeja» en el personal. El título «Mesa de Partes Virtual · Plataforma» se vuelve un enlace al panel. Son enlaces y no botones (RNF-32). Los textos van en usted y sin dos puntos en medio de las frases.

### Carga sin fin (T522)

Las consultas de la web tienen un tiempo máximo de carga de 15 segundos y, pasado ese tiempo o agotados los reintentos, se muestra el mensaje «No pudimos cargar la información a tiempo. Revise su conexión e inténtelo de nuevo.» con el botón «Reintentar». Se resuelve con un componente común y se aplica a «Mi cuenta» y a las demás pantallas de la plataforma.

## R-238 Enmienda 36 (P172): el tiempo agotado no es un error final en el sondeo del pago

### Interacción

T522 puso a las lecturas del cliente de la API un tiempo máximo de 15 segundos (`tiempo_agotado`). El retorno del pago sondea el estado cada 3 segundos durante 60 segundos (FR-281). Con una consulta colgada, el límite la corta a los 15 segundos y la pantalla pasa a «No pudimos consultar el estado de su pago», antes de que el reloj de 60 segundos la lleve a «Su pago aún no se confirma».

### Decisión

En el sondeo, `tiempo_agotado` equivale a «aún sin respuesta»: la consulta cortada se reemplaza por otra en el siguiente ciclo y la pantalla sigue en «Estamos confirmando su pago». El reloj de 60 segundos es el único que cierra la espera. Los demás errores se muestran como hasta ahora. No cambia el cliente ni el límite de T522, que sigue valiendo para el resto de las pantallas. La búsqueda de otras pantallas con sondeo (`refetchInterval`) solo encontró el retorno del pago; los temporizadores de `PantallaDeRegistro` y `PantallaDeActivacionDeInvitacion` son cuentas regresivas que no consultan la API.

## R-239 Enmienda 37 (P173): ejecución local de las pruebas E2E y de carga

### Entorno

Solo los contenedores locales que levanta Aspire (PostgreSQL 18 y Redis), la API, el Worker y Vite, con cuentas y datos ficticios. Antes de empezar se comprueba que Docker corre y que el entorno no define `ConnectionStrings__*` (solo se miran los nombres). Nunca se tocan Neon, Upstash, R2, Resend ni Mercado Pago reales. `web/.env.e2e` lo ignora git y no se imprime.

### Orden

1. E2E con `npm run e2e` y luego `npm run e2e:criterio`.
2. k6: humo local, estrés local por etapas vigilando la memoria (si el equipo se queda sin memoria se baja `MPV_K6_MAX_USUARIOS`, se repite y se documenta el punto de quiebre) y, al final, `demo-render.js` contra Render en solo lectura, después de despertar `/alive`.
3. Cada fallo se clasifica como prueba mal escrita, defecto real de la aplicación o dependencia del entorno. Solo se corrigen pruebas, scripts y documentos, con un máximo de dos rondas. Un defecto real se reporta sin corregirlo.
4. Se marcan T300 y T519 solo con los números reales. Al terminar se detienen únicamente los procesos iniciados en la corrida.

### Dependencias

`k6` es un ejecutable externo y no está instalado en esta máquina. La corrida de carga necesita que la persona responsable lo instale.

## R-240 Enmienda 38 (P175): nombre accesible de los enlaces de la bandeja y cierre de T300

### Hallazgo

La ejecución local de T300 (R-239) mostró que axe reporta `label-content-name-mismatch` (WCAG 2.5.3, nivel A de WCAG 2.1) en la bandeja del personal. El enlace de cada fila muestra «Abrir expediente» o «Tomar expediente» y su `aria-label` es «Abrir el expediente 2026-000123», que no contiene el texto visible. Quien dicta órdenes por voz diría «Abrir expediente» y no activaría el enlace.

### Decisión

El nombre accesible empieza con el texto visible y agrega el número al final («Abrir expediente 2026-000123»). Se escribe primero una prueba que compara el nombre accesible con el texto visible y se confirma en rojo. Una búsqueda de solo lectura revisa los demás `aria-label` de `web/src` con el mismo patrón y se corrigen solo los que lo incumplen. No se tocan otros defectos.

Para T300, los enlaces por número de las pruebas usan `exact: true` y el segundo inicio de sesión seguido de una cuenta con segundo factor se resuelve en la prueba, sin puertas traseras ni cambios al servidor de autenticación. El máximo es de tres rondas de ejecución.

## R-241 Enmienda 39 (P176): marca «Reemplazado» en el legajo y E2E-05 con el flujo real

### Hallazgo

Tras una subsanación, la API envía `reemplazado: true` en el documento original, pero con el legajo de T498 la pantalla del personal usa `LegajoDelExpediente`, que no pinta la marca. La lista simple `Documentos` solo se usa sin legajo. Es un defecto de la aplicación (FR-292).

E2E-05 suponía un paso «Aprobar y firmar» en Secretaría. En la ruta sembrada (mesa de partes, Secretaría con visto bueno, Dirección que aprueba y firma, y Secretaría que notifica) la pantalla ofrece el campo del documento resultado solo en el paso de Dirección.

### Decisión

El legajo marca «Reemplazado» al documento original, con la prueba primero en rojo. La ruta sembrada no se cambia. E2E-05 se reescribe con el flujo real y las mismas cuentas, sin cambiar su objetivo ni sus aserciones críticas: mesa verifica y deriva, el responsable de Secretaría toma y da el visto bueno, Dirección toma, adjunta el documento resultado y firma, se notifica y el administrado abre la notificación en su casilla. Se actualizan el encabezado de la prueba y `docs/pruebas-e2e.md`.

## R-242 Enmienda 40 (P177): documentación de entrega, alcance diferido y limitaciones conocidas

### Decisión

Solo documentación, sin cambio de código, de contrato ni de modelo de datos. Se escriben `README.md` de la raíz para quien abre el repositorio por primera vez, `docs/escalabilidad.md` (criterios 8, 9 y 11) y `docs/evidencias/resumen-de-pruebas.md`. Ninguno lleva credenciales, claves ni cadenas de conexión. El de escalabilidad describe solo lo que existe en el código (frontend en el borde de Cloudflare, API sin estado propio, Hangfire sobre PostgreSQL, HybridCache con Redis, índices, RLS y pooling de Npgsql con conexión directa a Neon) y marca como propuesta lo que no existe (varias instancias, servidor de trabajos aparte, réplicas de lectura, particionado, pooler de sesión, caché en el borde). El resumen de pruebas toma sus cifras de `docs/evidencias/k6/`, de `docs/evidencias/e2e/criterio.json` y de las notas de `tasks.md`. Lo que no consta allí se escribe «pendiente de captura», en especial el total de pruebas del backend y la cobertura medida del último CI.

### Alcance diferido

El asistente virtual (chatbot) sigue diferido y sin tarea, porque no figura en la rúbrica (R-234 y la falta 17 de la enmienda 32).

### Desviaciones de TDD y limitaciones conocidas

- T512, «Mi cuenta» del superadministrador. Las pruebas se vieron en rojo, pero se ejecutan contra la API simulada de la web y no contra el servidor real.
- T523, sondeo del pago. Hay una prueba del tiempo agotado (la de T367), pero no una de la primera consulta que agota el tiempo.
- T516, sello de firma. La medida y la posición se validan numéricamente, sin renderizar el PDF para comparar la imagen.
- El campo `indicacion` del contrato de la bandeja no se rellena. La indicación sí se guarda como comentario del movimiento de derivación (nota de T396).
- El canal de SMS está apagado por defecto y los avisos salen por correo.
- El pago está en modo de prueba de Mercado Pago y no cobra dinero real.
- Tres escenarios E2E son manuales (E2E-14, E2E-15 y E2E-16) por usar códigos de un solo uso o el entorno del proveedor de pagos.
- Las mediciones de carga son locales y están limitadas por un equipo de 7,8 GB de RAM.
- La firma es electrónica simple.
