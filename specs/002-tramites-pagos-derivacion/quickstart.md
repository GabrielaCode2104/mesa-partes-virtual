# Guía de validación de punta a punta: Módulo 2 — Trámites TUPA, pagos y derivación de expedientes

**Fecha**: 2026-12-01 | **Plan**: [plan.md](./plan.md) | **Especificación**: [spec.md](./spec.md) | **Contrato**: [contracts/openapi.yaml](./contracts/openapi.yaml)

**Estado**: **planificada**. Describe cómo se validará el módulo cuando esté implementado; ningún comando de esta guía existe todavía, salvo los del módulo 1 (que se reutilizan). Sigue la estructura de la guía del [módulo 1](../001-instituciones-auth-casilla/quickstart.md). Nada de lo que sigue instala paquetes ni cambia la arquitectura.

## 1. Requisitos previos

- Todo lo del módulo 1: .NET 10 SDK, Node 26, Docker (Aspire, PostgreSQL y Redis en contenedores), Visual Studio 2026 o VS Code, y los User Secrets de la solución con la clave maestra local.
- **Sin cuenta de Mercado Pago** para el recorrido local (modo `Simulado`, sección 3).
- Para el modo `Prueba` (sección 5): una aplicación de Mercado Pago de Perú con **credenciales de prueba** y un **usuario comprador de prueba**, creadas por la persona responsable en el panel de Mercado Pago. Se guardan solo en User Secrets o en la pantalla «Pagos en línea», **nunca en el repositorio**.
- Para la demostración en vivo (sección 6): `cloudflared` instalado en la máquina de la demostración y el Worker desplegado (T088, planificado).

## 2. Preparación

1. Arrancar la solución con el AppHost de Aspire (igual que en el módulo 1). Las migraciones del módulo 2 se aplican con `--preparar-base-de-datos`.
2. Configurar el modo de pago en los User Secrets del proyecto de la API: `MercadoPago:Modo` = `Simulado` (valor por defecto en `Development`). En cualquier otro entorno `Simulado` **impide arrancar** la aplicación (FR-262).
3. Entrar como administrador de la institución de demostración y abrir **Trámites (TUPA)**. Si la lista está vacía, pulsar **Cargar TUPA de ejemplo** (`POST /admin/tramites/semilla`): crea los cinco trámites y, si la institución no tenía horario, uno de demostración (lunes a viernes, 8:00 a 13:00 y 14:00 a 17:00). Comprobar costos: constancia de estudios S/ 15.00, certificado de estudios S/ 30.00, traslado S/ 20.00, duplicado de libreta S/ 20.00 y constancia de matrícula gratuita.
4. En **Pagos en línea**, guardar credenciales ficticias (en modo `Simulado` no se verifican con Mercado Pago). La pantalla debe mostrar «termina en ····» y nunca el valor completo.
5. Sembrar personal con el segundo factor ya configurado: una persona de mesa de partes, una responsable de área (Secretaría), un director y un administrado con casilla (y, para la prueba de FR-240, una cuenta con perfil de personal y de administrado).

## 3. Recorrido de punta a punta en modo simulado

Cada paso cita su historia o requerimiento. Las pantallas son las del lienzo versión 37 (37 a 60).

| # | Paso | Resultado esperado |
|---|------|--------------------|
| 1 | Sin iniciar sesión, abrir la portada y **Ver trámites** (37, 38) | Catálogo con costo, plazo, área y requisitos; «Gratuito» donde corresponde; ningún trámite inactivo (FR-205) |
| 2 | Como administrado: **Presentar este trámite** → **¿Para quién?** (60) en representación de un estudiante, relación **apoderado** | Se piden nombres, DNI (8 dígitos), grado o año de egreso (FR-268, FR-269); un DNI igual al propio se rechaza con un mensaje claro |
| 3 | **Adjuntar** (39): subir una carta poder en PDF; probar un `.exe` renombrado a `.pdf`, un archivo de 6 MB y el onceavo archivo | Solo el PDF válido se acepta; los demás se rechazan con el formato y el límite (FR-209). Con relación **padre** o **madre** el paso dice que no hay nada que adjuntar (FR-270). Nunca se pide copia del DNI (FR-271) |
| 4 | **Declarar y enviar** (40) | Número `2026-000001`, constancia de presentación y estado «pendiente de pago». Un doble clic crea un solo expediente (FR-210 a FR-213) |
| 5 | **Pagar** (41): leer el aviso de que el pago no se devuelve automáticamente y pulsar el botón | Redirección a la página de pago simulada (42); el monto es el del TUPA, no uno del navegador (FR-216, FR-217, FR-259) |
| 6 | En la página simulada, elegir **Aprobar** | El navegador vuelve a `/pago/retorno` y solo muestra «estamos confirmando»; **el estado cambia por el webhook firmado**, no por la redirección (FR-219, FR-220). Luego (43) aparece «pagado», la constancia de pago con su código y el expediente pasa a **en revisión** con el plazo corriendo |
| 7 | Repetir el paso 6 con **Rechazar** en otro expediente, y volver a pagar | Estado «rechazado» con el motivo en lenguaje simple; el expediente sigue pendiente de pago y se puede pagar otra vez sin crear otro (escenario 8 de la historia 3) |
| 8 | Como mesa de partes: abrir la bandeja (52) y el expediente (55); **Verificar los requisitos** (57) | Una fila por requisito que corresponda y, en representación, «Relación con el estudiante verificada con los registros de la institución» (FR-266). Con todo conforme se deriva a Secretaría; el cambio de área exige motivo y queda como desvío (FR-236) |
| 9 | Repetir con un requisito **no conforme** y **Observar** (56) | Pasa a «observado» con el requisito preseleccionado; el plazo se suspende; el administrado recibe el aviso en su casilla (y en `/dev/mensajes`) (FR-231) |
| 10 | Como administrado: **Subsanar** (46) | Vuelve a revisión; el plazo se reanuda con los días que quedaban; la hoja de ruta guarda la suspensión (FR-243) |
| 11 | Como responsable de área: **Tomar**, adjuntar la respuesta en PDF y **Enviar a Dirección** (55) | «En atención» y luego «para aprobación y firma»; el SHA-256 de la respuesta queda registrado (FR-239) |
| 12 | Como director: **Aprobar y firmar** (58) | «Resuelto»; la firma guarda quién, cuándo y el SHA-256 recalculado; la pantalla recuerda que es firma electrónica simple (FR-246, FR-247) |
| 13 | Como Secretaría: **Notificar** (59), dentro del horario y luego fuera de él | La respuesta se deposita en la casilla con su constancia; fuera del horario, la constancia dice que surte efecto a primera hora del siguiente día hábil; llegan el correo y el SMS a `/dev/mensajes` (FR-248 a FR-250) |
| 14 | Como administrado: abrir la notificación (47) | Queda registrada la primera lectura (acuse automático, sin botón de confirmación) y se ven los días hábiles restantes (FR-251) |
| 15 | Ver el **seguimiento** (45) y las **constancias** (48); imprimir una con el navegador | Resumen de estado sin comentarios internos; constancia con código y huella; sin datos personales (FR-233, FR-244) |
| 16 | Como personal con casilla propia, abrir un expediente propio y uno donde es beneficiario | `403 expediente_propio` y evento de auditoría (FR-240) |

## 4. Pruebas del pago con el simulador (webhook)

En `Development`, `POST /dev/mercadopago/simular` envía mensajes al endpoint real. Comprobar:

- **Firma válida** → el pago se aprueba una vez. **Firma inválida o ausente** → `401`, nada cambia y queda `pago.webhook_rechazado`.
- **El mismo mensaje 10 veces** (`repeticiones: 10`) → un pago aprobado, una constancia de pago, un solo conjunto de avisos (SC-203).
- **`ts` antiguo** (`firma: antigua`) → rechazado por tolerancia.
- **Monto o referencia distintos** en la consulta simulada → `discrepancia`, el pago no se aprueba y queda marcado para revisión.
- **Pago de un expediente archivado** → el pago queda registrado sin reabrir el expediente, aparece en **Pagos por reembolsar** (51) y el administrado recibe el aviso (FR-265).
- **Reembolso**: en la pantalla 51, **Registrar reembolso** con motivo; con `resultado: reembolsado` el pago pasa a «reembolsado» y sale de la lista. Repetirlo no reembolsa dos veces (FR-267).
- En un entorno que no sea `Development` o `Testing`, `/dev/mercadopago/*` responde `404`.

## 5. Modo `Prueba` con Mercado Pago real

1. Guardar en **Pagos en línea** el token y el secreto de webhook de **prueba** y elegir el modo `prueba`. El servidor comprueba el token con Mercado Pago y que la cuenta sea de Perú.
2. Copiar la **dirección de notificación** que muestra la pantalla en el panel de Webhooks de Mercado Pago (evento de pagos).
3. Pagar con una **tarjeta de prueba** de Mercado Pago. La página de pago es la de Mercado Pago: el sistema no recibe datos de tarjeta (FR-216).
4. Comprobar que el expediente cambia de estado solo cuando llega el webhook y que la pantalla indica que el entorno es de prueba (FR-224).
5. **Probar también con Yape** si el sandbox lo ofrece en Checkout Pro: la pantalla previa dice «Puede pagar con tarjeta o Yape» (FR-216); el pagador usa el comprador de prueba, una pestaña de incógnito y los datos de prueba que indica la página oficial de Yape (research R-221). Un pago que queda pendiente se aprueba después por el mismo webhook. Anotar en R-221 qué ocurrió con la disponibilidad, el tope y el reembolso.

## 6. Demostración en vivo con túnel de Cloudflare

Misma topología que producción (research R-210): Mercado Pago llama a la dirección de la institución, el Worker la reenvía y el túnel lleva la llamada a la API local.

1. Con la API local en marcha, abrir un túnel: `cloudflared tunnel --url http://localhost:{puerto-de-la-API}`. Entrega una dirección `https://….trycloudflare.com` que **cambia en cada ejecución** (para una dirección fija se usa un *named tunnel* con un nombre en la zona de Cloudflare).
2. Configurar esa dirección como origen del Worker (secreto del Worker en Cloudflare, no en el repositorio) y comprobar `https://{subdominio}.mesadepartesvirtual.win/api/institucion/actual`.
3. Pagar con una tarjeta de prueba y observar el webhook en los registros (sin datos personales).
4. Al terminar, volver a apuntar el Worker al backend real y cerrar el túnel.

Si el Worker no está desplegado todavía, la demostración usa el modo `Simulado` (sección 3).

## 7. Comprobaciones de la enmienda cruzada (FR-264)

1. Con al menos un trámite activo, intentar guardar un horario sin tramos (pantalla 26): `409 horario_con_tramites_activos`, el mensaje lista los trámites afectados, nada cambia y queda `horario.actualizacion_rechazada`.
2. Desactivar todos los trámites y repetir: se guarda.
3. Con la institución sin horario, intentar activar un trámite: `409 horario_requerido` (FR-260).

## 8. Pruebas automatizadas

| Comando | Qué cubre |
|---------|-----------|
| `dotnet test --filter Category!=Cloud` | Unitarias y de integración con Testcontainers del módulo 1 y del módulo 2 |
| `dotnet test tests/MesaPartes.Architecture.Tests` | Reglas de capas, el simulador fuera de producción y el puerto del horario |
| `dotnet test --collect:"XPlat Code Coverage"` | Cobertura por las dos puertas (Domain y Application; Infrastructure y Api), mínimo 90 % de líneas |
| `npm test` en `web/` | Pruebas de la interfaz |
| Playwright en `e2e/` | Flujos críticos: **presentar un trámite**, **pagar** con el simulador y **notificar en la casilla**, más la derivación completa |
| axe con Playwright | Accesibilidad de las pantallas 37 a 60 |
| k6 (`load/`) | Humo de las bandejas con 5 000 expedientes (p95 de la bandeja menor de 2 s) |

## 9. Criterios de éxito que se verifican

| Criterio | Cómo se verifica |
|----------|------------------|
| SC-201 | Cronometrar la presentación de un trámite gratuito (4 pasos, menos de 5 minutos) |
| SC-202 | Pruebas de integración con monto, moneda o trámite alterados y webhooks con firma inválida o referencia distinta |
| SC-203 | El mismo webhook 10 veces en paralelo (sección 4) |
| SC-204 | Revisión de la base de datos, los registros y el tráfico: ningún dato de tarjeta; la redirección no cambia estados |
| SC-205 | El recorrido de la sección 3, pasos 4 a 14, con la hoja de ruta completa |
| SC-206 | Tabla de casos de la calculadora de plazos (research R-208, R-218) |
| SC-207 | Pruebas de aislamiento por cada tabla nueva (research R-218) |
| SC-208 | Cada notificación genera constancia, correo y SMS (en `/dev/mensajes`) y registra depósito y lectura. Enmienda 30 (P164): el SMS solo con `Mensajeria:CanalSms = Encendido` y un celular verificado |
| SC-209 | La verificación pública responde en menos de 1 s y sin datos personales (P2) |
| SC-210 | Cobertura de 90 % en las dos puertas y los tres flujos críticos de Playwright en verde antes del 9 de diciembre de 2026 (la entrega es el 11) |
| SC-211 | Prueba de usabilidad con al menos 5 personas |

## 10. Antes de la entrega

- [ ] Verificar el número del artículo del TUO de la Ley 27444 sobre observaciones (PA-01) y el literal del Decreto Legislativo 1246 sobre la copia del DNI en El Peruano; hasta entonces la interfaz no cita número.
- [ ] Confirmar en el sandbox de Mercado Pago de Perú: la plantilla exacta de la firma del webhook de órdenes (hoy es una suposición, R-222), la unidad de `ts`, los alfanuméricos de `data.id`, que la creación de la orden devuelva `checkout_url` y los medios de pago que ofrece la página de Checkout Pro Orders (¿aparece Yape?).
- [ ] Confirmar en el sandbox que Yape aparece en Checkout Pro, su tope y si admite reembolso (research R-221).
- [ ] Revisar que no hay secretos en el código ni en el repositorio y que ningún registro contiene datos personales (SC-007).
- [ ] Validar con asesoría legal los plazos de conservación provisionales (research R-219) y la convención de cómputo de plazos (research R-208).
- [ ] Ejecutar la guía completa en un entorno limpio.
